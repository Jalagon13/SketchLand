using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    internal sealed class ReturnHomeAudio
    {
        [SerializeField] private bool _enabled = true;
        [SerializeField, Range(0, 2)] private float _volume = 1;
        [SerializeField] private AudioClip _tick;
        [SerializeField, Range(0, 1)] private float _tickVolume = .26f;
        [SerializeField, Range(.25f, 2)] private float _tickStartPitch = .8f;
        [SerializeField, Range(.25f, 2)] private float _tickEndPitch = 1.4f;
        [SerializeField] private AnimationCurve _tickPitchCurve = AnimationCurve.Linear(0, 0, 1, 1);

        [SerializeField] private AudioClip _pop;
        [SerializeField, Range(0, 1)] private float _popVolume = .34f;
        [SerializeField, Range(.5f, 2)] private float _popPitch = 1.55f;

        private readonly List<FMOD.Channel> _voices = new();
        private int _ticksPlayed;

        internal void Begin() => _ticksPlayed = 0;

        internal void RevealSegments(int visible, int count)
        {
            // A slow frame can expose several cells. Each gets its own pitch.
            while (_ticksPlayed < visible)
            {
                float position = count > 1 ? (float)_ticksPlayed / (count - 1) : 0;
                _ticksPlayed++;
                Play(_tick, _tickVolume, Mathf.Lerp(_tickStartPitch, _tickEndPitch, _tickPitchCurve.Evaluate(position)));
            }
        }

        internal void Expand()
        {
            Stop();
            Play(_pop, _popVolume, _popPitch);
        }

        private void Play(AudioClip clip, float volume, float pitch)
        {
            if (!_enabled || clip == null || AudioManager.Instance == null) return;
            var voice = AudioManager.Instance.PlayInterfaceClip(clip, volume * _volume, pitch);
            if (voice.hasHandle()) _voices.Add(voice);
        }

        internal void Stop()
        {
            foreach (var voice in _voices) voice.stop();
            _voices.Clear();
        }
    }
}
