using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;

namespace SketchLand
{
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        private EventInstance _surfaceAmbienceInstance;
        private readonly Dictionary<AudioClip, FMOD.Sound> _interfaceSounds = new();
        private Bus _masterBus;
        private float _masterVolume = 1f;
        private Coroutine _pendingAmbience;

        private void Awake() 
        {
            Instance = this;
        }

        private IEnumerator Start()
        {
            // Web builds download FMOD banks asynchronously.
            while (!RuntimeManager.HaveAllBanksLoaded) yield return null;
            _masterBus = RuntimeManager.GetBus("bus:/");
            _masterBus.setVolume(_masterVolume);
        }

        private void OnDestroy()
        {
            StopSurfaceAmbience();
            if (RuntimeManager.IsInitialized)
                foreach (var sound in _interfaceSounds.Values) sound.release();
            _interfaceSounds.Clear();
        }

        // Play imported PCM clips on the same FMOD mixer as Studio events.
        // OPENMEMORY copies the samples once. Each playback owns its channel.
        internal FMOD.Channel PlayInterfaceClip(AudioClip clip, float volume, float pitch)
        {
            var system = RuntimeManager.CoreSystem;
            if (!_interfaceSounds.TryGetValue(clip, out var sound))
            {
                var samples = new float[clip.samples * clip.channels];
                if (!clip.GetData(samples, 0)) return default;
                var bytes = new byte[samples.Length * sizeof(float)];
                System.Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
                var info = new FMOD.CREATESOUNDEXINFO
                {
                    cbsize = Marshal.SizeOf<FMOD.CREATESOUNDEXINFO>(),
                    length = (uint)bytes.Length,
                    numchannels = clip.channels,
                    defaultfrequency = clip.frequency,
                    format = FMOD.SOUND_FORMAT.PCMFLOAT
                };
                const FMOD.MODE mode = FMOD.MODE.OPENMEMORY | FMOD.MODE.OPENRAW | FMOD.MODE._2D | FMOD.MODE.LOOP_OFF;
                var result = system.createSound(bytes, mode, ref info, out sound);
                if (result != FMOD.RESULT.OK)
                {
                    Debug.LogWarning($"Could not prepare {clip.name} for FMOD ({result})", clip);
                    return default;
                }
                _interfaceSounds.Add(clip, sound);
            }

            FMOD.ChannelGroup group = default;
            if (_masterBus.isValid()) _masterBus.getChannelGroup(out group);
            if (system.playSound(sound, group, true, out var channel) != FMOD.RESULT.OK) return default;
            channel.setVolume(volume * (group.hasHandle() ? 1 : _masterVolume));
            channel.setPitch(pitch);
            channel.setPaused(false);
            return channel;
        }

        // Play a sound one time at a specific world position
        public void PlayOneShot(EventReference sound, Vector3 worldPos)
        {
            RuntimeManager.PlayOneShot(sound, worldPos);
        }

        public void StartSurfaceAmbience(EventReference ambience)
        {
            if (_surfaceAmbienceInstance.isValid() || _pendingAmbience != null) return;

            _pendingAmbience = StartCoroutine(StartAmbienceWhenLoaded(ambience));
        }

        private IEnumerator StartAmbienceWhenLoaded(EventReference ambience)
        {
            // Always defer one frame so the coroutine handle is assigned before completion.
            yield return null;
            while (!RuntimeManager.HaveAllBanksLoaded) yield return null;

            _pendingAmbience = null;
            _surfaceAmbienceInstance = RuntimeManager.CreateInstance(ambience);
            var result = _surfaceAmbienceInstance.start();
            if (result != FMOD.RESULT.OK)
                Debug.LogError($"Could not start forest ambience: {result}", this);
        }

        public void StopSurfaceAmbience()
        {
            if (_pendingAmbience != null)
            {
                StopCoroutine(_pendingAmbience);
                _pendingAmbience = null;
            }
            if (!_surfaceAmbienceInstance.isValid()) return;

            _surfaceAmbienceInstance.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
            _surfaceAmbienceInstance.release();
            _surfaceAmbienceInstance = default;
        }

        // connected to pause menu volume slider
        public void SetMasterVolume(float volume) 
        {
            _masterVolume = volume;
            if (_masterBus.isValid()) _masterBus.setVolume(volume);
        }
    }
}
