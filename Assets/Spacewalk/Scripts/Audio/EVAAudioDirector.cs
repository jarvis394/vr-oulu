using System.Collections;
using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Manages EVA audio: seamless ambient spacesuit audio, realistic task-specific mechanical
    /// progress SFX (ratchet wrench, solar crank, oscilloscope rotary dial, coolant valve),
    /// warm game-style completion chimes, and procedural fallbacks.
    /// </summary>
    public class EVAAudioDirector : MonoBehaviour
    {
        [Header("Ambient EVA Audio (Seamless Crossfade Loop)")]
        public AudioClip ambienceClip;
        [Range(0f, 1f)] public float ambienceVolume = 0.42f;
        [Range(0f, 1f)] public float lobbyAmbienceMultiplier = 0.62f;
        public float ambienceCrossfadeSeconds = 3.5f;

        [Header("ISS Cupola & Free Roam Space Ambience Music (Seamless Loop)")]
        public AudioClip cupolaAmbienceClip;
        [Range(0f, 1f)] public float cupolaAmbienceVolume = 0.06f;
        public float cupolaFadeInSeconds = 2.4f;
        public float cupolaFadeOutSeconds = 0.55f;

        [Header("SFX Mix Balance")]
        [Range(0f, 1f)] public float sfxVolume = 0.35f;

        [Header("Task Progress SFX (Auto-loaded from Resources/Audio if empty)")]
        public AudioClip[] wrenchTurnClips;
        public AudioClip[] solarCrankClips;
        public AudioClip[] commsDialClips;
        public AudioClip[] coolantValveClips;

        [Header("Task Step & Completion SFX (Auto-loaded from Resources/Audio if empty)")]
        public AudioClip clampLockClip;
        public AudioClip solarWingLockClip;
        public AudioClip signalLockClip;
        public AudioClip stepLockOverrideClip;
        public AudioClip taskCompleteOverrideClip;
        public AudioClip missionWinOverrideClip;

        [Header("Meteorite Storm & Warning SFX (Auto-loaded from Resources/Audio if empty)")]
        public AudioClip debrisWarningOverrideClip;
        public AudioClip debrisShieldedClip;
        public AudioClip debrisHitClip;

        [Header("Mission Control Radio Briefings (Auto-loaded from Resources/Audio if empty)")]
        [Range(0f, 1f)] public float radioVolume = 0.55f;
        public AudioClip radioSolarEn;
        public AudioClip radioSolarFi;
        public AudioClip radioCoolantEn;
        public AudioClip radioCoolantFi;
        public AudioClip radioCommsEn;
        public AudioClip radioCommsFi;
        public AudioClip radioPatchEn;
        public AudioClip radioPatchFi;

        private AudioSource sfxSource;
        private AudioSource progressSfxSource;
        private AudioSource alertSfxSource;
        private AudioSource radioVoiceSource;
        private AudioSource breathingSource;
        private AudioSource ambienceA;
        private AudioSource ambienceB;
        private AudioSource cupolaMusicSource;
        private bool usingAmbienceA = true;
        private bool isCrossfading;
        private float crossfadeTimer;
        private float currentAmbienceScale = 0.62f;
        private float targetAmbienceScale = 0.62f;
        private float radioDuckScale = 1f;
        private float initialFadeIn;
        private bool cupolaMusicTargetActive;
        private float cupolaMusicFade01;
        private Coroutine radioBriefingCoroutine;

        private int wrenchVariantCursor;
        private int solarVariantCursor;
        private int dialVariantCursor;
        private int valveVariantCursor;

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
            sfxSource.pitch = 1f;

            progressSfxSource = gameObject.AddComponent<AudioSource>();
            progressSfxSource.spatialBlend = 0f;
            progressSfxSource.playOnAwake = false;
            progressSfxSource.pitch = 1f;

            alertSfxSource = gameObject.AddComponent<AudioSource>();
            alertSfxSource.spatialBlend = 0f;
            alertSfxSource.playOnAwake = false;
            alertSfxSource.pitch = 1f;

            radioVoiceSource = gameObject.AddComponent<AudioSource>();
            radioVoiceSource.spatialBlend = 0f;
            radioVoiceSource.playOnAwake = false;
            radioVoiceSource.loop = false;
            radioVoiceSource.pitch = 1f;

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

            cupolaMusicSource = gameObject.AddComponent<AudioSource>();
            cupolaMusicSource.spatialBlend = 0f;
            cupolaMusicSource.loop = true;
            cupolaMusicSource.playOnAwake = false;
            cupolaMusicSource.volume = 0f;

            SynthesizeAllClips();
            LoadGeneratedSfxAssets();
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
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateCupolaMusic(dt);

            if (ambienceClip == null || ambienceA == null || ambienceB == null) return;

            initialFadeIn = Mathf.Clamp01(initialFadeIn + dt * 0.25f);
            currentAmbienceScale = Mathf.Lerp(currentAmbienceScale, targetAmbienceScale, 1f - Mathf.Exp(-dt * 2.5f));
            bool radioTalking = radioVoiceSource != null && radioVoiceSource.isPlaying;
            float targetDuck = radioTalking ? 0.55f : 1f;
            radioDuckScale = Mathf.Lerp(radioDuckScale, targetDuck, 1f - Mathf.Exp(-dt * (radioTalking ? 8f : 3.5f)));
            float masterVol = ambienceVolume * currentAmbienceScale * radioDuckScale * initialFadeIn;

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

        public void SetCupolaMusicActive(bool active)
        {
            cupolaMusicTargetActive = active;
        }

        private void UpdateCupolaMusic(float dt)
        {
            if (cupolaAmbienceClip == null || cupolaMusicSource == null) return;

            if (cupolaMusicSource.clip != cupolaAmbienceClip)
            {
                cupolaMusicSource.clip = cupolaAmbienceClip;
                cupolaMusicSource.loop = true;
            }

            if (cupolaMusicTargetActive)
            {
                if (!cupolaMusicSource.isPlaying)
                {
                    cupolaMusicSource.volume = 0f;
                    cupolaMusicSource.Play();
                }

                float rate = cupolaFadeInSeconds > 0.01f ? (1f / cupolaFadeInSeconds) : 100f;
                cupolaMusicFade01 = Mathf.MoveTowards(cupolaMusicFade01, 1f, dt * rate);
            }
            else
            {
                float rate = cupolaFadeOutSeconds > 0.01f ? (1f / cupolaFadeOutSeconds) : 100f;
                cupolaMusicFade01 = Mathf.MoveTowards(cupolaMusicFade01, 0f, dt * rate);

                if (cupolaMusicFade01 <= 0.0001f && cupolaMusicSource.isPlaying)
                {
                    cupolaMusicSource.Stop();
                    cupolaMusicSource.time = 0f;
                }
            }

            // Smooth S-curve fade so entry and exit feel seamless
            float shaped = cupolaMusicFade01 * cupolaMusicFade01 * (3f - 2f * cupolaMusicFade01);
            cupolaMusicSource.volume = cupolaAmbienceVolume * shaped;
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

        public void PlayWrenchClick() => PlayTaskProgress(EVATaskKind.ThermalPatch, 0f, 1f);

        public void PlayTaskProgress(EVATaskKind taskKind, float progress01 = 0f, float volumeScale = 1f)
        {
            if (progressSfxSource == null) return;

            float clampedProg = Mathf.Clamp01(progress01);
            AudioClip chosen = null;
            float baseVolume = 0.88f;
            float pitch = 1f;

            switch (taskKind)
            {
                case EVATaskKind.ThermalPatch:
                    chosen = PickRoundRobin(wrenchTurnClips, ref wrenchVariantCursor);
                    baseVolume = 0.82f;
                    // Bolt tightens slightly across clicks + tiny organic hand jitter
                    pitch = Mathf.Lerp(0.97f, 1.05f, clampedProg) + Random.Range(-0.018f, 0.018f);
                    break;

                case EVATaskKind.SolarPanel:
                    chosen = PickRoundRobin(solarCrankClips, ref solarVariantCursor);
                    baseVolume = 0.78f;
                    pitch = Mathf.Lerp(0.96f, 1.06f, clampedProg) + Random.Range(-0.015f, 0.015f);
                    break;

                case EVATaskKind.CommsDish:
                    chosen = PickRoundRobin(commsDialClips, ref dialVariantCursor);
                    baseVolume = 0.80f;
                    // Subtle pitch tracking across 1..7 oscilloscope dial steps
                    pitch = Mathf.Lerp(0.92f, 1.12f, clampedProg);
                    break;

                case EVATaskKind.CoolantValve:
                    chosen = PickRoundRobin(coolantValveClips, ref valveVariantCursor);
                    baseVolume = 0.78f;
                    // Valve gets slightly firmer/higher as the leak seals shut
                    pitch = Mathf.Lerp(0.94f, 1.07f, clampedProg) + Random.Range(-0.015f, 0.015f);
                    break;
            }

            if (chosen == null)
            {
                chosen = clickClip;
                baseVolume = 0.50f;
                pitch = 1f;
            }

            if (chosen == null) return;
            progressSfxSource.pitch = Mathf.Clamp(pitch, 0.8f, 1.25f);
            progressSfxSource.PlayOneShot(chosen, Mathf.Clamp01(baseVolume * volumeScale * sfxVolume));
        }

        public void PlayStepLock()
        {
            AudioClip clip = stepLockOverrideClip != null ? stepLockOverrideClip : lockChimeClip;
            if (clip != null) sfxSource?.PlayOneShot(clip, 0.56f * sfxVolume);
        }

        public void PlayTaskStepLock(EVATaskKind taskKind)
        {
            AudioClip clip = null;
            float vol = 0.58f;

            switch (taskKind)
            {
                case EVATaskKind.ThermalPatch:
                    clip = clampLockClip;
                    vol = 0.62f;
                    break;
                case EVATaskKind.SolarPanel:
                    clip = solarWingLockClip;
                    vol = 0.58f;
                    break;
                case EVATaskKind.CommsDish:
                    clip = signalLockClip;
                    vol = 0.54f;
                    break;
            }

            if (clip == null) clip = stepLockOverrideClip != null ? stepLockOverrideClip : lockChimeClip;
            if (clip != null) sfxSource?.PlayOneShot(clip, vol * sfxVolume);
        }

        public void PlayTaskComplete() => PlayTaskComplete(0f);

        public void PlayTaskComplete(float delaySeconds)
        {
            AudioClip clip = taskCompleteOverrideClip != null ? taskCompleteOverrideClip : taskCompleteClip;
            if (clip == null || sfxSource == null) return;

            float vol = 0.60f * sfxVolume;
            if (delaySeconds > 0.005f && isActiveAndEnabled)
            {
                StartCoroutine(PlayDelayedOneShot(clip, vol, delaySeconds));
            }
            else
            {
                sfxSource.PlayOneShot(clip, vol);
            }
        }

        public void PlayRecoilHiss() => sfxSource?.PlayOneShot(recoilHissClip, 0.55f * sfxVolume);

        public void PlayWarningBeep() => PlayWarningBeep(3);

        public void PlayWarningBeep(int secondsRemaining)
        {
            AudioClip clip = debrisWarningOverrideClip != null ? debrisWarningOverrideClip : warningBeepClip;
            if (clip == null || alertSfxSource == null) return;

            // Gentle tension lift as meteorite impact approaches (4 -> 3 -> 2 -> 1s)
            float pitch = secondsRemaining <= 1 ? 1.12f
                        : secondsRemaining == 2 ? 1.05f
                        : secondsRemaining == 3 ? 1.00f
                        : 0.95f;
            alertSfxSource.pitch = pitch;
            float vol = (debrisWarningOverrideClip != null ? 0.32f : 0.42f) * sfxVolume;
            alertSfxSource.PlayOneShot(clip, vol);
        }

        public void PlayDebrisWave(bool wasHit)
        {
            AudioClip clip = wasHit
                ? (debrisHitClip != null ? debrisHitClip : debrisRoarClip)
                : (debrisShieldedClip != null ? debrisShieldedClip : debrisRoarClip);
            if (clip == null || sfxSource == null) return;

            float vol = (wasHit
                ? (debrisHitClip != null ? 0.88f : 0.78f)
                : (debrisShieldedClip != null ? 0.74f : 0.40f)) * sfxVolume;
            sfxSource.PlayOneShot(clip, vol);
        }

        public void PlayTetherZip() => sfxSource?.PlayOneShot(tetherZipClip, 0.45f * sfxVolume);

        public void PlayMissionWin()
        {
            AudioClip clip = missionWinOverrideClip != null ? missionWinOverrideClip : missionWinClip;
            if (clip != null) sfxSource?.PlayOneShot(clip, 0.64f * sfxVolume);
        }

        public void PlayMissionLose() => sfxSource?.PlayOneShot(missionLoseClip, 0.60f * sfxVolume);

        public void PlayTaskRadioBriefing(EVATaskKind taskKind, float delaySeconds = 0f)
        {
            StopTaskRadioBriefing();
            if (radioVoiceSource == null) return;

            if (delaySeconds > 0.005f && isActiveAndEnabled)
            {
                radioBriefingCoroutine = StartCoroutine(PlayTaskRadioBriefingDelayed(taskKind, delaySeconds));
            }
            else
            {
                PlayTaskRadioBriefingImmediate(taskKind);
            }
        }

        public void StopTaskRadioBriefing()
        {
            if (radioBriefingCoroutine != null)
            {
                StopCoroutine(radioBriefingCoroutine);
                radioBriefingCoroutine = null;
            }
            if (radioVoiceSource != null && radioVoiceSource.isPlaying)
            {
                radioVoiceSource.Stop();
            }
        }

        private IEnumerator PlayTaskRadioBriefingDelayed(EVATaskKind taskKind, float delaySeconds)
        {
            yield return new WaitForSecondsRealtime(delaySeconds);
            radioBriefingCoroutine = null;
            PlayTaskRadioBriefingImmediate(taskKind);
        }

        private void PlayTaskRadioBriefingImmediate(EVATaskKind taskKind)
        {
            if (radioVoiceSource == null) return;
            AudioClip clip = GetTaskRadioClip(taskKind, SpacewalkLocalization.IsFinnish);
            if (clip == null) return;

            radioVoiceSource.Stop();
            radioVoiceSource.clip = clip;
            radioVoiceSource.volume = Mathf.Clamp01(radioVolume);
            radioVoiceSource.Play();
        }

        private AudioClip GetTaskRadioClip(EVATaskKind taskKind, bool finnish)
        {
            switch (taskKind)
            {
                case EVATaskKind.SolarPanel:
                    return finnish && radioSolarFi != null ? radioSolarFi : radioSolarEn;
                case EVATaskKind.CoolantValve:
                    return finnish && radioCoolantFi != null ? radioCoolantFi : radioCoolantEn;
                case EVATaskKind.CommsDish:
                    return finnish && radioCommsFi != null ? radioCommsFi : radioCommsEn;
                case EVATaskKind.ThermalPatch:
                    return finnish && radioPatchFi != null ? radioPatchFi : radioPatchEn;
                default:
                    return null;
            }
        }

        private IEnumerator PlayDelayedOneShot(AudioClip clip, float volume, float delaySeconds)
        {
            yield return new WaitForSecondsRealtime(delaySeconds);
            if (sfxSource != null && clip != null)
            {
                sfxSource.PlayOneShot(clip, volume);
            }
        }

        private static AudioClip PickRoundRobin(AudioClip[] clips, ref int cursor)
        {
            if (clips == null || clips.Length == 0) return null;
            for (int tries = 0; tries < clips.Length; tries++)
            {
                int idx = cursor % clips.Length;
                cursor = (cursor + 1) % clips.Length;
                if (clips[idx] != null) return clips[idx];
            }
            return null;
        }

        private void LoadGeneratedSfxAssets()
        {
            if (IsClipArrayEmpty(wrenchTurnClips))
            {
                wrenchTurnClips = LoadResourceClips(
                    "Audio/sfx_progress_wrench_01",
                    "Audio/sfx_progress_wrench_02",
                    "Audio/sfx_progress_wrench_03");
            }
            if (IsClipArrayEmpty(solarCrankClips))
            {
                solarCrankClips = LoadResourceClips(
                    "Audio/sfx_progress_solar_01",
                    "Audio/sfx_progress_solar_02",
                    "Audio/sfx_progress_solar_03");
            }
            if (IsClipArrayEmpty(commsDialClips))
            {
                commsDialClips = LoadResourceClips(
                    "Audio/sfx_progress_dial_01",
                    "Audio/sfx_progress_dial_02");
            }
            if (IsClipArrayEmpty(coolantValveClips))
            {
                coolantValveClips = LoadResourceClips(
                    "Audio/sfx_progress_valve_01",
                    "Audio/sfx_progress_valve_02",
                    "Audio/sfx_progress_valve_03");
            }

            if (clampLockClip == null) clampLockClip = Resources.Load<AudioClip>("Audio/sfx_step_clamp_lock");
            if (solarWingLockClip == null) solarWingLockClip = Resources.Load<AudioClip>("Audio/sfx_step_solar_wing");
            if (signalLockClip == null) signalLockClip = Resources.Load<AudioClip>("Audio/sfx_step_signal_lock");
            if (stepLockOverrideClip == null) stepLockOverrideClip = Resources.Load<AudioClip>("Audio/sfx_step_lock");
            if (taskCompleteOverrideClip == null) taskCompleteOverrideClip = Resources.Load<AudioClip>("Audio/sfx_task_complete");
            if (missionWinOverrideClip == null) missionWinOverrideClip = Resources.Load<AudioClip>("Audio/sfx_mission_win");
            if (debrisWarningOverrideClip == null) debrisWarningOverrideClip = Resources.Load<AudioClip>("Audio/sfx_debris_warning");
            if (debrisShieldedClip == null) debrisShieldedClip = Resources.Load<AudioClip>("Audio/sfx_debris_shielded");
            if (debrisHitClip == null) debrisHitClip = Resources.Load<AudioClip>("Audio/sfx_debris_hit");
            if (cupolaAmbienceClip == null) cupolaAmbienceClip = Resources.Load<AudioClip>("Audio/cupola_space_ambience");

            if (radioSolarEn == null) radioSolarEn = Resources.Load<AudioClip>("Audio/radio_task_solar_en");
            if (radioSolarFi == null) radioSolarFi = Resources.Load<AudioClip>("Audio/radio_task_solar_fi");
            if (radioCoolantEn == null) radioCoolantEn = Resources.Load<AudioClip>("Audio/radio_task_coolant_en");
            if (radioCoolantFi == null) radioCoolantFi = Resources.Load<AudioClip>("Audio/radio_task_coolant_fi");
            if (radioCommsEn == null) radioCommsEn = Resources.Load<AudioClip>("Audio/radio_task_comms_en");
            if (radioCommsFi == null) radioCommsFi = Resources.Load<AudioClip>("Audio/radio_task_comms_fi");
            if (radioPatchEn == null) radioPatchEn = Resources.Load<AudioClip>("Audio/radio_task_patch_en");
            if (radioPatchFi == null) radioPatchFi = Resources.Load<AudioClip>("Audio/radio_task_patch_fi");
        }

        private static bool IsClipArrayEmpty(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return true;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) return false;
            }
            return true;
        }

        private static AudioClip[] LoadResourceClips(params string[] paths)
        {
            var loaded = new AudioClip[paths.Length];
            int count = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                loaded[i] = Resources.Load<AudioClip>(paths[i]);
                if (loaded[i] != null) count++;
            }
            return count > 0 ? loaded : null;
        }

        private void SynthesizeAllClips()
        {
            const int sr = 22050;
            clickClip = CreateToneClip("WrenchClick", sr, 0.14f, (t, dur) =>
            {
                // Clean dry multi-tooth mechanical fallback
                float s = 0f;
                float[] clicks = { 0.005f, 0.032f, 0.062f, 0.096f };
                for (int i = 0; i < clicks.Length; i++)
                {
                    float dt = t - clicks[i];
                    if (dt < 0f) continue;
                    float env = Mathf.Exp(-dt * 180f);
                    s += (Mathf.Sin(2f * Mathf.PI * 1680f * dt) * 0.45f +
                          Mathf.Sin(2f * Mathf.PI * 2890f * dt) * 0.35f +
                          Mathf.Sin(2f * Mathf.PI * 520f * dt) * 0.30f) * env;
                }
                return s * 0.65f;
            });

            lockChimeClip = CreateWarmArpeggioClip("StepLock", sr, 0.42f,
                new[] { 0.005f, 0.095f }, new[] { 523.25f, 783.99f }, 0.24f);

            taskCompleteClip = CreateWarmArpeggioClip("TaskComplete", sr, 1.15f,
                new[] { 0.008f, 0.10f, 0.195f, 0.30f }, new[] { 392.00f, 523.25f, 659.25f, 783.99f }, 0.42f);

            recoilHissClip = CreateNoiseClip("RecoilHiss", sr, 0.42f, 0.22f, true);
            debrisRoarClip = CreateNoiseClip("DebrisRoar", sr, 0.85f, 0.09f, false);

            warningBeepClip = CreateToneClip("WarnBeep", sr, 0.28f, (t, dur) =>
            {
                // Clean dual-pulse EVA radar fallback (no harsh sawtooth)
                float s = 0f;
                if (t >= 0.006f && t <= 0.11f)
                {
                    float dt = t - 0.006f;
                    float env = Mathf.Clamp01(dt / 0.006f) * Mathf.Clamp01((0.11f - t) / 0.025f);
                    s += Mathf.Sin(2f * Mathf.PI * 860f * dt) * env * 0.42f;
                }
                if (t >= 0.135f && t <= 0.26f)
                {
                    float dt = t - 0.135f;
                    float env = Mathf.Clamp01(dt / 0.006f) * Mathf.Clamp01((0.26f - t) / 0.03f);
                    s += Mathf.Sin(2f * Mathf.PI * 660f * dt) * env * 0.36f;
                }
                return s;
            });

            tetherZipClip = CreateToneClip("TetherZip", sr, 0.26f, (t, dur) =>
            {
                float f = Mathf.Lerp(240f, 620f, t / dur);
                float env = Mathf.Sin((t / dur) * Mathf.PI);
                return Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.4f;
            });

            missionWinClip = CreateWarmArpeggioClip("MissionWin", sr, 1.55f,
                new[] { 0.01f, 0.14f, 0.27f, 0.41f, 0.58f }, new[] { 523.25f, 587.33f, 659.25f, 783.99f, 1046.50f }, 0.52f);

            missionLoseClip = CreateToneClip("MissionLose", sr, 0.75f, (t, dur) =>
            {
                float f = Mathf.Lerp(230f, 95f, t / dur);
                float saw = 2f * ((f * t) % 1f) - 1f;
                return saw * Mathf.Clamp01(1f - t / dur) * 0.5f;
            });

            // Soft low-passed muffled EVA breathing cycle (3.4s loop)
            breathingLoopClip = CreateBreathingLoop("EVABreathing", sr, 3.4f);
        }

        private static AudioClip CreateWarmArpeggioClip(string name, int sr, float duration, float[] starts, float[] freqs, float decaySec)
        {
            int samples = Mathf.Max(1, Mathf.FloorToInt(sr * duration));
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                float sum = 0f;
                for (int n = 0; n < starts.Length && n < freqs.Length; n++)
                {
                    float dt = t - starts[n];
                    if (dt < 0f) continue;
                    float atk = dt < 0.012f ? Mathf.Sin(0.5f * Mathf.PI * (dt / 0.012f)) : 1f;
                    atk *= atk;
                    float env1 = atk * Mathf.Exp(-dt / decaySec);
                    float env2 = atk * Mathf.Exp(-dt / (decaySec * 0.42f));
                    float w = 2f * Mathf.PI * freqs[n] * dt;
                    sum += (Mathf.Sin(w) * env1 + 0.18f * Mathf.Sin(2f * w) * env2) * 0.36f;
                }
                float tailFade = t > duration - 0.06f ? Mathf.Clamp01((duration - t) / 0.06f) : 1f;
                data[i] = Mathf.Clamp(sum * tailFade, -1f, 1f);
            }
            var clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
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
