using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Procedurally synthesizes all spacesuit EVA audio clips at startup (zero external WAV dependencies).
    /// Produces tactile muffled breathing, wrench clicks, valve hiss, radar warnings, debris impact, and chimes.
    /// </summary>
    public class EVAAudioDirector : MonoBehaviour
    {
        [Header("Ambient EVA Audio (Seamless Crossfade Loop)")]
        public AudioClip ambienceClip;
        [Range(0f, 1f)] public float ambienceVolume = 0.42f;
        [Range(0f, 1f)] public float lobbyAmbienceMultiplier = 0.62f;
        public float ambienceCrossfadeSeconds = 3.5f;

        private AudioSource sfxSource;
        private AudioSource breathingSource;
        private AudioSource ambienceA;
        private AudioSource ambienceB;
        private bool usingAmbienceA = true;
        private bool isCrossfading;
        private float crossfadeTimer;
        private float currentAmbienceScale = 0.62f;
        private float targetAmbienceScale = 0.62f;
        private float initialFadeIn;

        private AudioClip clickClip;
        private AudioClip lockChimeClip;
        private AudioClip taskCompleteClip;
        private AudioClip recoilHissClip;
        private AudioClip warningBeepClip;
        private AudioClip debrisRoarClip;
        private AudioClip tetherZipClip;
        private AudioClip missionWinClip;
        private AudioClip missionLoseClip;
        private AudioClip breathingLoopClip;

        private void Awake()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.spatialBlend = 0f;
            sfxSource.playOnAwake = false;

            breathingSource = gameObject.AddComponent<AudioSource>();
            breathingSource.spatialBlend = 0f;
            breathingSource.loop = true;
            breathingSource.volume = 0.08f;

            ambienceA = gameObject.AddComponent<AudioSource>();
            ambienceA.spatialBlend = 0f;
            ambienceA.loop = false;
            ambienceA.playOnAwake = false;
            ambienceA.volume = 0f;

            ambienceB = gameObject.AddComponent<AudioSource>();
            ambienceB.spatialBlend = 0f;
            ambienceB.loop = false;
            ambienceB.playOnAwake = false;
            ambienceB.volume = 0f;

            SynthesizeAllClips();
            breathingSource.clip = breathingLoopClip;
        }

        private void Start()
        {
            StartAmbienceLoop();
        }

        private void StartAmbienceLoop()
        {
            if (ambienceClip == null || ambienceA == null || ambienceB == null) return;
            ambienceA.clip = ambienceClip;
            ambienceB.clip = ambienceClip;
            usingAmbienceA = true;
            isCrossfading = false;
            crossfadeTimer = 0f;
            initialFadeIn = 0f;
            ambienceA.time = 0f;
            ambienceA.volume = 0f;
            ambienceA.Play();
        }

        private void Update()
        {
            if (ambienceClip == null || ambienceA == null || ambienceB == null) return;

            float dt = Time.deltaTime;
            initialFadeIn = Mathf.Clamp01(initialFadeIn + dt * 0.65f);
            currentAmbienceScale = Mathf.Lerp(currentAmbienceScale, targetAmbienceScale, 1f - Mathf.Exp(-dt * 2.5f));
            float masterVol = ambienceVolume * currentAmbienceScale * initialFadeIn;

            float fadeDur = Mathf.Clamp(ambienceCrossfadeSeconds, 0.25f, ambienceClip.length * 0.45f);
            AudioSource active = usingAmbienceA ? ambienceA : ambienceB;
            AudioSource next = usingAmbienceA ? ambienceB : ambienceA;

            if (!active.isPlaying && !isCrossfading)
            {
                active.time = 0f;
                active.Play();
            }

            if (!isCrossfading)
            {
                active.volume = masterVol;
                next.volume = 0f;

                if (active.time >= ambienceClip.length - fadeDur)
                {
                    isCrossfading = true;
                    crossfadeTimer = 0f;
                    next.time = 0f;
                    next.volume = 0f;
                    next.Play();
                }
            }
            else
            {
                crossfadeTimer += dt;
                float u = Mathf.Clamp01(crossfadeTimer / fadeDur);
                // Equal-power crossfade so the loop seam is completely seamless
                active.volume = masterVol * Mathf.Cos(u * Mathf.PI * 0.5f);
                next.volume = masterVol * Mathf.Sin(u * Mathf.PI * 0.5f);

                if (u >= 1f)
                {
                    active.Stop();
                    active.volume = 0f;
                    next.volume = masterVol;
                    usingAmbienceA = !usingAmbienceA;
                    isCrossfading = false;
                    crossfadeTimer = 0f;
                }
            }
        }

        public void SetBreathingActive(bool active, float o2Ratio)
        {
            targetAmbienceScale = active ? 1f : lobbyAmbienceMultiplier;

            // When the real NASA EVA ambience track is assigned, it already contains authentic spacesuit breathing
            if (ambienceClip != null)
            {
                if (breathingSource != null && breathingSource.isPlaying) breathingSource.Stop();
                return;
            }

            if (breathingSource == null) return;
            if (active && !breathingSource.isPlaying) breathingSource.Play();
            else if (!active && breathingSource.isPlaying) breathingSource.Stop();

            if (active)
            {
                // Breathing speeds up slightly when O2 gets low
                breathingSource.pitch = Mathf.Lerp(1.28f, 0.92f, Mathf.Clamp01(o2Ratio));
                breathingSource.volume = Mathf.Lerp(0.16f, 0.07f, Mathf.Clamp01(o2Ratio));
            }
        }

        public void PlayWrenchClick() => sfxSource?.PlayOneShot(clickClip, 0.55f);
        public void PlayStepLock() => sfxSource?.PlayOneShot(lockChimeClip, 0.65f);
        public void PlayTaskComplete() => sfxSource?.PlayOneShot(taskCompleteClip, 0.75f);
        public void PlayRecoilHiss() => sfxSource?.PlayOneShot(recoilHissClip, 0.6f);
        public void PlayWarningBeep() => sfxSource?.PlayOneShot(warningBeepClip, 0.52f);
        public void PlayDebrisWave(bool wasHit) => sfxSource?.PlayOneShot(debrisRoarClip, wasHit ? 0.85f : 0.42f);
        public void PlayTetherZip() => sfxSource?.PlayOneShot(tetherZipClip, 0.45f);
        public void PlayMissionWin() => sfxSource?.PlayOneShot(missionWinClip, 0.75f);
        public void PlayMissionLose() => sfxSource?.PlayOneShot(missionLoseClip, 0.7f);

        private void SynthesizeAllClips()
        {
            const int sr = 22050;
            clickClip = CreateToneClip("WrenchClick", sr, 0.08f, (t, dur) =>
            {
                float env = Mathf.Exp(-t * 48f);
                float metallic = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 1250f * t)) * 0.35f +
                                 Mathf.Sin(2f * Mathf.PI * 340f * t) * 0.65f;
                return metallic * env;
            });

            lockChimeClip = CreateToneClip("StepLock", sr, 0.24f, (t, dur) =>
            {
                float f = t < 0.10f ? 520f : 780f;
                float env = Mathf.Exp(-t * 10f);
                return Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.7f;
            });

            taskCompleteClip = CreateToneClip("TaskComplete", sr, 0.55f, (t, dur) =>
            {
                float f = t < 0.14f ? 440f : (t < 0.28f ? 659f : 880f);
                float env = Mathf.Clamp01(1f - t / dur);
                return (Mathf.Sin(2f * Mathf.PI * f * t) * 0.7f + Mathf.Sin(4f * Mathf.PI * f * t) * 0.2f) * env;
            });

            recoilHissClip = CreateNoiseClip("RecoilHiss", sr, 0.42f, 0.22f, true);
            debrisRoarClip = CreateNoiseClip("DebrisRoar", sr, 0.85f, 0.09f, false);

            warningBeepClip = CreateToneClip("WarnBeep", sr, 0.18f, (t, dur) =>
            {
                float f = Mathf.Lerp(920f, 660f, t / dur);
                float saw = 2f * ((f * t) % 1f) - 1f;
                float env = Mathf.Clamp01(1f - t / dur);
                return saw * env * 0.45f;
            });

            tetherZipClip = CreateToneClip("TetherZip", sr, 0.26f, (t, dur) =>
            {
                float f = Mathf.Lerp(240f, 620f, t / dur);
                float env = Mathf.Sin((t / dur) * Mathf.PI);
                return Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.4f;
            });

            missionWinClip = CreateToneClip("MissionWin", sr, 0.9f, (t, dur) =>
            {
                float f = t < 0.2f ? 523.25f : (t < 0.4f ? 659.25f : (t < 0.6f ? 783.99f : 1046.5f));
                float env = Mathf.Clamp01(1f - t / dur);
                return Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.6f;
            });

            missionLoseClip = CreateToneClip("MissionLose", sr, 0.75f, (t, dur) =>
            {
                float f = Mathf.Lerp(230f, 95f, t / dur);
                float saw = 2f * ((f * t) % 1f) - 1f;
                return saw * Mathf.Clamp01(1f - t / dur) * 0.5f;
            });

            // Soft low-passed muffled EVA breathing cycle (3.4s loop)
            breathingLoopClip = CreateBreathingLoop("EVABreathing", sr, 3.4f);
        }

        private static AudioClip CreateToneClip(string name, int sr, float duration, System.Func<float, float, float> sampleFn)
        {
            int samples = Mathf.Max(1, Mathf.FloorToInt(sr * duration));
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                data[i] = Mathf.Clamp(sampleFn(t, duration), -1f, 1f);
            }
            var clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateNoiseClip(string name, int sr, float duration, float smoothing, bool brightHiss)
        {
            int samples = Mathf.Max(1, Mathf.FloorToInt(sr * duration));
            float[] data = new float[samples];
            var rng = new System.Random(name.GetHashCode());
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float u = i / (float)samples;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * smoothing;
                float val = brightHiss ? (white * 0.45f + lp * 0.55f) : lp;
                float env = Mathf.Pow(1f - u, 1.8f);
                data[i] = Mathf.Clamp(val * env * 1.4f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateBreathingLoop(string name, int sr, float duration)
        {
            int samples = Mathf.FloorToInt(sr * duration);
            float[] data = new float[samples];
            var rng = new System.Random(7731);
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float u = i / (float)samples;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.045f;
                // Inhale 0.05..0.42, Exhale 0.52..0.90
                float inhale = u >= 0.05f && u <= 0.42f ? Mathf.Sin((u - 0.05f) / 0.37f * Mathf.PI) : 0f;
                float exhale = u >= 0.52f && u <= 0.90f ? Mathf.Sin((u - 0.52f) / 0.38f * Mathf.PI) * 0.75f : 0f;
                data[i] = Mathf.Clamp(lp * (inhale + exhale) * 1.6f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
