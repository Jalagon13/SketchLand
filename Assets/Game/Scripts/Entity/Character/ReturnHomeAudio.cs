using System;
using System.Collections.Generic;
using UnityEngine;

namespace SketchLand
{
    [Serializable]
    internal sealed class ReturnHomeAudio
    {
        [Serializable]
        private class Sound
        {
            public AudioClip clip;
            [Range(0, 1)] public float volume = 1;
        }

        [Serializable]
        private sealed class Cue : Sound
        {
            [Range(.25f, 2)] public float pitch = 1;
        }

        [SerializeField] private bool _enabled = true;
        [SerializeField, Range(0, 2)] private float _volume = 1;
        [SerializeField] private Sound _tick = new();
        [SerializeField] private Cue _compress = new();
        [SerializeField] private Cue _expand = new();
        [SerializeField, Range(.25f, 2)] private float _tickStartPitch = .8f;
        [SerializeField, Range(.25f, 2)] private float _tickEndPitch = 1.4f;
        [SerializeField] private AnimationCurve _tickPitchCurve = AnimationCurve.Linear(0, 0, 1, 1);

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
                Play(_tick, Mathf.Lerp(_tickStartPitch, _tickEndPitch, _tickPitchCurve.Evaluate(position)));
            }
        }

        internal void Compress(float duration) => Sweep(_compress, duration);
        internal void Expand(float duration) => Sweep(_expand, duration);

        private void Sweep(Cue cue, float duration)
        {
            StopVoices();
            if (cue.clip != null && duration > 0)
                Play(cue, cue.pitch * cue.clip.length / duration);
        }

        private void Play(Sound sound, float pitch)
        {
            if (!_enabled || sound.clip == null || AudioManager.Instance == null) return;
            var voice = AudioManager.Instance.PlayInterfaceClip(sound.clip, sound.volume * _volume, pitch);
            if (voice.hasHandle()) _voices.Add(voice);
        }

        internal void StopVoices()
        {
            foreach (var voice in _voices) voice.stop();
            _voices.Clear();
        }
    }
}
