using Unity.Netcode.Components;
using UnityEngine;

namespace SketchLand
{
    [DisallowMultipleComponent] // Prevents you from adding the ClientNetworkTransform to the object more than once.
    public class ClientNetworkTransform : NetworkTransform
    {
        // Fall damage is evaluated on the server. Reset its history on the same
        // tick the owner's teleport arrives, without a separately ordered RPC.
        protected override void OnNetworkTransformStateUpdated(ref NetworkTransformState oldState, ref NetworkTransformState newState)
        {
            base.OnNetworkTransformStateUpdated(ref oldState, ref newState);
            if (newState.IsTeleportingNextFrame && !newState.IsSynchronizing &&
                TryGetComponent(out ServerCharacter character) && character.RootState is PlayerRootState)
            {
                character.ResetTeleportMotion();
                character.Recall?.ReceivedTeleport();
            }
        }

        /// <summary>
        /// Used to determine who can write to this transform. Owner client only.
        /// This imposes state to the server. This is putting trust on your clients. Make sure no security-sensitive features use this transform.
        /// </summary>
        protected override bool OnIsServerAuthoritative()
        {
            return false;
        }
    }
}
