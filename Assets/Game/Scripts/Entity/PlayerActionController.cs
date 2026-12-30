using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    public enum PlayerActionKind { None, Swing, BowCharge, BowReleased, Mining }

    /// <summary>Gameplay only. No Animator, bones, IK, tween, or animation profile dependencies.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerActionController : MonoBehaviour
    {
        private const int MaxStrikeTargets = 5;
        private const float StrikeHitDelay = 0.04f;
        internal const float SwingStrikeStart = 0.42f;
        internal const float SwingStrikeEnd = 0.52f;

        [Tooltip("World-space offset from the character root. Never follows animated bones.")]
        [SerializeField] private Vector2 _projectileOriginOffset = new(0f, 0.4f);
        [SerializeField] private Vector2 _meleeOriginOffset = new(0f, 0.55f);

        public PlayerActionKind Kind { get; private set; }
        public uint Revision { get; private set; }
        public uint ShotSequence { get; private set; }
        public uint ImpactSequence { get; private set; }
        public float StartedAt { get; private set; }
        public float ReleasedAt { get; private set; }
        public float Charge { get; private set; }
        public float SwingProgress => _swingClock.Progress;
        public float SwingDuration { get; private set; }
        public float SwingHalfArc { get; private set; }
        public float SwingReach { get; private set; }
        public Vector2 AimDirection { get; private set; } = Vector2.right;
        public Vector2 AimPoint { get; private set; }
        public Vector2 ProjectileOrigin => (Vector2)transform.position + _projectileOriginOffset;
        public Vector2 MeleeOrigin => (Vector2)transform.position + _meleeOriginOffset;
        public ItemSO Item { get; private set; }
        public bool IsCharging => Kind == PlayerActionKind.BowCharge;
        public bool IsSwinging => Kind == PlayerActionKind.Swing;
        public bool IsMining => Kind == PlayerActionKind.Mining;
        internal bool IsMiningHeld => _toolUseMode is ToolUseMode.Mining or ToolUseMode.MiningFromSwing;
        public bool IsAiming => IsCharging || IsSwinging || IsMining;
        public bool BlocksSprint => IsCharging;
        public event Action<ItemSO> Consumed;
        public void ReportConsumed(ItemSO item) => Consumed?.Invoke(item);

        // Optional semantic gameplay cues, e.g. "Interact". Presentation chooses how to show them.
        public event Action<string> Cue;
        public void ReportCue(string cue) => Cue?.Invoke(cue);

        private ServerCharacter _character;
        private Player _actor;
        private InventorySlot _sourceSlot;
        private readonly PlayerActionClock _swingClock = new();
        private double _nextSwingAt;
        private bool _repeatBow;
        private bool _automaticDraw;
        private bool _queuedDraw;
        private double _drawStartedAt;
        private enum ToolUseMode { None, Combat, Mining, MiningFromSwing }
        // The input can stay held after its current tile or swing ends.
        private ToolUseMode _toolUseMode;
        private TileLayer _miningGrid;
        private Vector2Int _miningCell;
        private ushort _miningTileId;
        private double _miningReadyAt;
        private double _lastMiningUpdate;
        private double _nextMiningSoundAt;

#if UNITY_EDITOR
        private const float StrikeGizmoDuration = 0.18f;
        private StrikeZone _strikeGizmoZone;
        private float _strikeGizmoUntil;
        private float _strikeGizmoZ;
#endif

        private void Awake() => _character = GetComponent<ServerCharacter>();

        public void SetAimPoint(Vector2 point)
        {
            AimPoint = point;
            if (!IsSwinging)
                AimDirection = DirectionTo(IsMining ? MeleeOrigin : ProjectileOrigin, point, AimDirection);
            if (IsAiming) _character.SetFacingOverride(AimDirection.x);
        }

        public static Vector2 DirectionTo(Vector2 origin, Vector2 target, Vector2 fallback)
        {
            Vector2 delta = target - origin;
            return delta.sqrMagnitude > 0.0001f ? delta.normalized : fallback;
        }

        private bool CanAct => isActiveAndEnabled && _character.Health != null
            && _character.Health.CurrentLifeState.Value != LifeState.Dead;

        private void Update()
        {
            if (_miningGrid != null && (!GameInput.Instance.PrimaryActionHeld || GameInput.Instance.IsGameplayInputBlocked
                || !WorldManager.Instance.IsWorldReady || WorldManager.Instance.MouseOverUI
                || (IsMining && !IsSameItemSelected())))
                StopMining();

            if (Kind == PlayerActionKind.None) return;
            if (!CanAct || _actor == null || _actor.Character != _character)
            {
                Cancel();
                return;
            }
            if (IsSwinging)
            {
                // Crossings are processed even when a slow frame skips over the impact moment.
                if (_swingClock.AdvanceTo(Time.time - StartedAt)) ResolveImpact();
                if (_swingClock.IsComplete) Cancel();
            }
            else if (IsCharging || Kind == PlayerActionKind.BowReleased)
            {
                UpdateBow((BowItemSO)Item);
            }
        }

        public bool TrySwing(Player actor, SwingItemSO item, Vector2 aimPoint)
        {
            if (!CanAct || IsSwinging || Time.timeAsDouble < _nextSwingAt
                || item == null || actor == null || actor.Character != _character) return false;
            Cancel();
            _actor = actor;
            Item = item;
            AimPoint = aimPoint;
            AimDirection = DirectionTo(MeleeOrigin, aimPoint, AimDirection);
            float swingCooldown = Mathf.Max(0.01f, item.SwingCooldown);
            SwingHalfArc = Mathf.Clamp(item.SwingArcAngle, 1, 360) * 0.5f;
            SwingReach = Mathf.Max(0.01f, item.StrikeReach);
            _nextSwingAt = Time.timeAsDouble + swingCooldown;
            float impact = Mathf.Clamp(item.ImpactFraction, SwingStrikeStart, SwingStrikeEnd);
            SwingDuration = Mathf.Max(0.01f, item.SwingDuration);
            _swingClock.Begin(SwingDuration, impact);
            Begin(PlayerActionKind.Swing);
            _character.SetFacingOverride(AimDirection.x);
            return true;
        }

        public void UseTool(Player actor, ToolItemSO tool, bool starting)
        {
            if (!CanAct || actor == null || actor.Character != _character
                || tool == null || !GameInput.Instance.PrimaryActionHeld || GameInput.Instance.IsGameplayInputBlocked)
                return;

            var world = WorldManager.Instance;
            var mining = MiningManager.Instance;
            if (!world.IsWorldReady || world.MouseOverUI || mining == null)
            {
                StopMining();
                return;
            }

            if (!starting && _toolUseMode == ToolUseMode.None) return;

            Vector2 aimPoint = WorldManager.ReadMouseWorldPosition();
            bool hasTarget = mining.TryGetMineableTarget(actor, tool, aimPoint, out var cell, out var tile);
            if (tool.TargetsBackground)
                _toolUseMode = ToolUseMode.Mining;
            else if (starting)
                _toolUseMode = hasTarget ? ToolUseMode.Mining : ToolUseMode.Combat;

            if (IsSwinging && Item != tool) return;

            // A swing can briefly cross a mineable tile. Only return to swinging
            // if this press began in combat; pure mining still waits for a target.
            if (!hasTarget && _toolUseMode == ToolUseMode.MiningFromSwing)
            {
                StopMining();
                _toolUseMode = ToolUseMode.Combat;
            }
            bool switchingFromCombat = IsSwinging || (!starting && _toolUseMode == ToolUseMode.Combat);
            if (_toolUseMode == ToolUseMode.Combat)
            {
                if (!hasTarget)
                {
                    TrySwing(actor, tool, aimPoint);
                    return;
                }
                _toolUseMode = ToolUseMode.MiningFromSwing;
            }

            if (!hasTarget)
            {
                StopMining();
                return;
            }

            TileLayer grid = world.Tiles.GetLayer(tool.TargetLayer);
            var root = cell - new Vector2Int(tile.OffsetX, tile.OffsetY);
            double now = Time.timeAsDouble;
            if (_miningGrid != grid || _miningCell != root || _miningTileId != tile.TileId)
            {
                Cancel();
                _miningGrid = grid;
                _miningCell = root;
                _miningTileId = tile.TileId;
                _miningReadyAt = switchingFromCombat ? now : now + Mathf.Max(0f, mining.TargetSwitchCooldown);
            }
            if (now < _miningReadyAt) return;

            if (!IsMining)
            {
                _actor = actor;
                Item = tool;
                _sourceSlot = InventoryInputManager.Instance.GetActiveInvSlot();
                _lastMiningUpdate = now;
                _nextMiningSoundAt = now;
                Begin(PlayerActionKind.Mining);
            }
            SetAimPoint(aimPoint);

            if (now >= _nextMiningSoundAt)
            {
                mining.PlayBreakingSound(tile.TileConfig, cell);
                _nextMiningSoundAt = now + MiningManager.StrokeInterval;
            }

            double elapsed = now - _lastMiningUpdate;
            _lastMiningUpdate = now;
            // Under-tier hits still swing and play impact audio, but never touch break progress.
            if (!tool.MeetsMiningTier(tile.TileConfig)) return;
            if (grid.AdvanceBreakProgress(cell, elapsed, tool.ToolMiningSpeed, now))
                StopMining();
        }

        public void EndToolUse()
        {
            _toolUseMode = ToolUseMode.None;
            StopMining();
        }

        internal void StopMining()
        {
            if (IsMining) Cancel();
            else _miningGrid = null;
        }

        public void StartCharge(Player actor, BowItemSO bow, Vector2 aimPoint)
        {
            if (!CanAct || IsSwinging || actor == null || actor.Character != _character || bow == null) return;
            if (IsCharging)
            {
                if (Item == bow && IsSameItemSelected()) _repeatBow = true;
                return;
            }
            if (Kind == PlayerActionKind.BowReleased && Item == bow && IsSameItemSelected()
                && Time.timeAsDouble < _drawStartedAt + bow.ShotInterval)
            {
                // A tap during release waits for the next draw instead of bypassing the fire rate.
                _queuedDraw = true;
                _repeatBow = true;
                return;
            }
            Cancel();
            BeginDraw(actor, bow, aimPoint, Time.timeAsDouble, false);
            _repeatBow = IsCharging;
        }

        public void StopBowRepeat()
        {
            _repeatBow = false;
            // A click commits its first arrow. Releasing during a later draw stops immediately.
            if (IsCharging && _automaticDraw) Cancel();
        }

        internal void ResumeHeldBow(Player actor, BowItemSO bow)
        {
            if (!_repeatBow || Kind != PlayerActionKind.None || !CanAct || actor.Character != _character
                || !bow.HasValidProjectile || SpawnOverlapsTerrain(ProjectileOrigin, bow.Projectile)) return;
            BeginDraw(actor, bow, WorldManager.MouseWorldPosition, Time.timeAsDouble, true);
        }

        private void InterruptDraw()
        {
            // Clear the pose but retain the held press. Explicit cancellation
            // (right click, changing items, etc.) always clears repeat instead.
            bool resume = _repeatBow && GameInput.Instance.PrimaryActionHeld;
            Cancel();
            _repeatBow = resume;
        }

        private void BeginDraw(Player actor, BowItemSO bow, Vector2 aimPoint, double start, bool automatic)
        {
            if (!bow.HasValidProjectile) { Cancel(); return; }
            _actor = actor;
            Item = bow;
            _sourceSlot = InventoryInputManager.Instance.GetActiveInvSlot();
            _automaticDraw = automatic;
            _queuedDraw = false;
            _drawStartedAt = start;
            Begin(PlayerActionKind.BowCharge);
            StartedAt = (float)start;
            SetAimPoint(aimPoint);
        }

        private void UpdateBow(BowItemSO bow)
        {
            if (!IsSameItemSelected() || GameInput.Instance.IsGameplayInputBlocked
                || !WorldManager.Instance.IsWorldReady)
            { Cancel(); return; }
            if (WorldManager.Instance.MouseOverUI)
            {
                if (IsCharging) InterruptDraw();
                else _queuedDraw = false;
                return;
            }

            if (!IsCharging)
            {
                double now = Time.timeAsDouble;
                double nextDrawAt = _drawStartedAt + Mathf.Max(bow.ShotInterval, bow.ChargeDuration);
                if ((!_queuedDraw && !_repeatBow) || now < nextDrawAt) return;
                // Carry normal frame overshoot forward, but never skip a draw after a stall.
                double start = now - nextDrawAt < bow.ChargeDuration ? nextDrawAt : now;
                BeginDraw(_actor, bow, WorldManager.MouseWorldPosition, start, !_queuedDraw);
                return;
            }

            if (!bow.HasValidProjectile) { Cancel(); return; }
            Charge = Mathf.Clamp01((float)((Time.timeAsDouble - _drawStartedAt) / bow.ChargeDuration));
            if (Charge < 1f) return;

            SetAimPoint(WorldManager.MouseWorldPosition);
            Vector2 origin = ProjectileOrigin;
            if (SpawnOverlapsTerrain(origin, bow.Projectile)) { InterruptDraw(); return; }
            var projectile = ProjectileManager.SpawnProjectile(bow.Projectile, origin,
                AimDirection * bow.LaunchSpeed, _character);
            if (projectile == null) { Cancel(); return; }
            Kind = PlayerActionKind.BowReleased;
            ReleasedAt = Time.time;
            ShotSequence++;
            _character.ClearFacingOverride();
            // Retain the release snapshot so presentation can observe it on its next frame.
        }

        private static bool SpawnOverlapsTerrain(Vector2 origin, ProjectileSO projectile)
        {
            if (projectile.IgnoreTileCollision) return false;
            Vector2 half = projectile.ColliderSize * 0.5f;
            for (int y = Mathf.FloorToInt(origin.y - half.y); y <= Mathf.FloorToInt(origin.y + half.y); y++)
                for (int x = Mathf.FloorToInt(origin.x - half.x); x <= Mathf.FloorToInt(origin.x + half.x); x++)
                {
                    var tile = WorldManager.Instance.Tiles.GetForeground(x, y);
                    if (tile.HasTile && tile.IsSolid) return true;
                }
            return false;
        }

        private void ResolveImpact()
        {
            var item = (SwingItemSO)Item;
            var zone = new StrikeZone(MeleeOrigin, AimDirection, SwingHalfArc, SwingReach);
#if UNITY_EDITOR
            // Capture the exact hit-test sector; do not follow the player after impact.
            _strikeGizmoZone = zone;
            _strikeGizmoZ = transform.position.z;
            _strikeGizmoUntil = Time.unscaledTime + StrikeGizmoDuration;
#endif
            var hit = new SyncHitData(item.MeleeDamage, item.KnockbackForce, _character.transform.position);
            QueueStrikeHits(zone, hit);
            WorldManager.Instance.Tiles.Foreground.BreakTilesInPlayerStrike(zone, ProjectileOrigin);
            ImpactSequence++;
        }

        private void QueueStrikeHits(StrikeZone zone, SyncHitData hit)
        {
            var terrain = WorldManager.Instance.Tiles.Foreground;
            Vector2 lineOfSightOrigin = ProjectileOrigin;
            // Snapshot targets before dealing damage, which can despawn entities.
            var targets = new List<(ServerCharacter Enemy, int Box)>(MaxStrikeTargets);
            var entities = EntityManager.Instance.Entities;
            for (int i = entities.Count - 1; i >= 0 && targets.Count < MaxStrikeTargets; i--)
                if (entities[i] is ServerCharacter enemy && enemy != _character
                    && enemy.gameObject.activeInHierarchy && enemy.DamageReceiver != null && enemy.Health != null
                    && enemy.Health.CurrentLifeState.Value == LifeState.Alive)
                {
                    for (int box = 0; box < enemy.HitboxCount; box++)
                    {
                        var part = enemy.Hitbox(box);
                        if (!zone.Intersects(part.Center, part.Size)
                            || !terrain.HasLineOfSight(lineOfSightOrigin, part.Center)) continue;
                        targets.Add((enemy, box));
                        break;
                    }
                }

            if (targets.Count > 0) StartCoroutine(ApplyStrikeHits(targets, hit, terrain, lineOfSightOrigin));
        }

        private IEnumerator ApplyStrikeHits(List<(ServerCharacter Enemy, int Box)> targets, SyncHitData hit,
            TileLayer terrain, Vector2 lineOfSightOrigin)
        {
            var delay = new WaitForSeconds(StrikeHitDelay);
            for (int i = 0; i < targets.Count; i++)
            {
                if (i > 0) yield return delay;
                if (!CanAct) yield break;

                var (target, box) = targets[i];
                if (target != null && target.gameObject.activeInHierarchy && target.DamageReceiver != null
                    && box < target.HitboxCount && terrain.HasLineOfSight(lineOfSightOrigin, target.Hitbox(box).Center))
                    target.DamageReceiver.ReceiveHit(hit);
            }
        }

        private void Begin(PlayerActionKind kind)
        {
            Kind = kind;
            StartedAt = Time.time;
            Charge = 0f;
            Revision++;
        }

        public void Cancel()
        {
            _miningGrid = null;
            _repeatBow = _queuedDraw = _automaticDraw = false;
            if (Kind == PlayerActionKind.None) return;
            Kind = PlayerActionKind.None;
            Item = null;
            _sourceSlot = null;
            _actor = null;
            Charge = 0f;
            _swingClock.Cancel();
            Revision++;
            _character.ClearFacingOverride();
        }

        private bool IsSameItemSelected()
        {
            var slot = InventoryInputManager.Instance.GetActiveInvSlot();
            return slot != null && slot == _sourceSlot && !slot.IsEmpty && slot.GetItemSO() == Item;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            EndToolUse();
            Cancel();
        }
        private void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            EndToolUse();
            if (IsCharging) Cancel();
        }
#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || Time.unscaledTime >= _strikeGizmoUntil) return;

            var zone = _strikeGizmoZone;
            Vector3 origin = new(zone.Origin.x, zone.Origin.y, _strikeGizmoZ);
            Vector3 start = Quaternion.Euler(0f, 0f, -zone.HalfAngle) * zone.Direction;
            Vector3 end = Quaternion.Euler(0f, 0f, zone.HalfAngle) * zone.Direction;
            var previousColor = UnityEditor.Handles.color;
            var previousMatrix = UnityEditor.Handles.matrix;
            var previousDepthTest = UnityEditor.Handles.zTest;
            try
            {
                UnityEditor.Handles.matrix = Matrix4x4.identity;
                UnityEditor.Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
                UnityEditor.Handles.color = new Color(0f, 1f, 1f, 0.2f);
                UnityEditor.Handles.DrawSolidArc(origin, Vector3.forward, start, zone.HalfAngle * 2f, zone.Reach);
                UnityEditor.Handles.color = new Color(0f, 1f, 1f, 0.7f);
                UnityEditor.Handles.DrawWireArc(origin, Vector3.forward, start, zone.HalfAngle * 2f, zone.Reach);
                if (zone.HalfAngle < 180f)
                {
                    UnityEditor.Handles.DrawLine(origin, origin + start * zone.Reach);
                    UnityEditor.Handles.DrawLine(origin, origin + end * zone.Reach);
                }
            }
            finally
            {
                UnityEditor.Handles.color = previousColor;
                UnityEditor.Handles.matrix = previousMatrix;
                UnityEditor.Handles.zTest = previousDepthTest;
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(ProjectileOrigin, 0.045f);
            Gizmos.DrawLine(ProjectileOrigin, ProjectileOrigin + AimDirection * 0.4f);
        }
#endif
    }
}
