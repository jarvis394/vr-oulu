using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Chore 3: Z1 Zenith Antenna Oscilloscope Tuning (Voices of the Void style!).
    /// - Target Frequency (1..7) and Target Amplitude (1..7) are randomized every mission, aiming the dish to a random angle.
    /// - Player 1 (Holder) twists LEFT/RIGHT on the Frequency dial to match wave speed (1/7..7/7).
    /// - Player 2 (Wrench) twists LEFT/RIGHT on the Amplitude dial to match wave height (1/7..7/7).
    /// - A live CRT/OLED oscilloscope right on the antenna panel draws both the target reference wave and the live wave.
    /// </summary>
    public class CommsDishTask : EVATaskBase
    {
        public const int MinPos = 1;
        public const int MaxPos = 7;
        public const float RequiredLockHoldSec = 1.4f;

        private const int ScopeWidth = 224;
        private const int ScopeHeight = 128;

        [Header("Scene References")]
        public Transform dishPivotTransform;
        public Transform frequencyDialTransform;
        public Transform amplitudeDialTransform;
        public EVAInteractable frequencyDialInteractable;
        public EVAInteractable amplitudeDialInteractable;
        public Renderer oscilloscopeScreenRenderer;
        public Renderer frequencyDialRenderer;
        public Renderer amplitudeDialRenderer;

        [Header("Materials")]
        public Material alignedMat;
        public Material misalignedMat;
        public Material dialIdleMat;

        private Texture2D scopeTex;
        private Color32[] scopePixels;
        private Material scopeRuntimeMat;
        private float scopeRedrawTimer;
        private float smoothedDishYaw;
        private float smoothedDishPitch;
        private float smoothedFreqStep = 4f;
        private float smoothedAmpStep = 4f;
        private Vector3 freqDialBasePos;
        private Vector3 ampDialBasePos;
        private bool dialBasesCaptured;
        private int lastFreqStep = -1;
        private int lastAmpStep = -1;
        private float freqPressKick;
        private float ampPressKick;

        private static readonly Color32 ColBg         = new Color32(8, 20, 28, 255);
        private static readonly Color32 ColGrid       = new Color32(18, 48, 58, 255);
        private static readonly Color32 ColAxis       = new Color32(28, 74, 88, 255);
        private static readonly Color32 ColTargetWave = new Color32(245, 172, 48, 255);  // warm amber reference wave
        private static readonly Color32 ColLiveWave   = new Color32(56, 214, 255, 255);  // crisp cyan live wave
        private static readonly Color32 ColLockedWave = new Color32(52, 238, 138, 255);  // bright emerald when synced!
        private static readonly Color32 ColLockBarBg  = new Color32(16, 36, 46, 255);

        public override bool HolderUsesTwistTool => true;

        private void Awake()
        {
            taskKind = EVATaskKind.CommsDish;
            displayTitle = "Antenna Wave Tune";
            physicsTakeaway = "Radio Waves: Match both frequency (wave speed) and amplitude (wave height) on the oscilloscope to lock the signal.";
            EnsureOscilloscopeTexture();
        }

        private void OnDestroy()
        {
            if (scopeTex != null) Destroy(scopeTex);
            if (scopeRuntimeMat != null) Destroy(scopeRuntimeMat);
        }

        private void EnsureOscilloscopeTexture()
        {
            if (scopeTex != null) return;

            scopeTex = new Texture2D(ScopeWidth, ScopeHeight, TextureFormat.RGBA32, false);
            scopeTex.filterMode = FilterMode.Bilinear;
            scopeTex.wrapMode = TextureWrapMode.Clamp;
            scopePixels = new Color32[ScopeWidth * ScopeHeight];

            if (oscilloscopeScreenRenderer != null)
            {
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                if (unlit == null) unlit = Shader.Find("Unlit/Texture");
                scopeRuntimeMat = new Material(unlit);
                scopeRuntimeMat.SetTexture("_BaseMap", scopeTex);
                scopeRuntimeMat.SetColor("_BaseColor", Color.white);
                oscilloscopeScreenRenderer.sharedMaterial = scopeRuntimeMat;
            }
        }

        public override void ResetTask(ref SpacewalkStatePacket state)
        {
            IsCompleted = false;

            // Randomize target Frequency (1..7) and target Amplitude (1..7) each run
            int targetFreq = Random.Range(MinPos, MaxPos + 1);
            int targetAmp  = Random.Range(MinPos, MaxPos + 1);

            // Start each player at a different position (at least 2 steps away from target)
            int startFreq = PickOffsetStart(targetFreq);
            int startAmp  = PickOffsetStart(targetAmp);

            state.taskStability   = 0f;         // 0..1 signal lock progress
            state.taskStep        = startFreq;  // Holder's current Frequency position (1..7)
            state.taskSubProgress = startAmp;   // Wrench's current Amplitude position (1..7)
            state.taskAuxA        = targetFreq; // Target Frequency (1..7)
            state.taskAuxB        = targetAmp;  // Target Amplitude (1..7)

            smoothedFreqStep = startFreq;
            smoothedAmpStep = startAmp;
        }

        private static int PickOffsetStart(int target)
        {
            for (int tries = 0; tries < 20; tries++)
            {
                int candidate = Random.Range(MinPos, MaxPos + 1);
                if (Mathf.Abs(candidate - target) >= 2) return candidate;
            }
            return target <= 4 ? MaxPos : MinPos;
        }

        public override TaskStepResult SimulateAuthoritative(
            float dt,
            ref SpacewalkStatePacket state,
            bool holderActive,
            bool wrenchAiming,
            int wrenchTwistDir,
            bool isTaskActive)
        {
            return SimulateAuthoritativeDual(dt, ref state, holderActive, false, 0, wrenchAiming, wrenchTwistDir, isTaskActive);
        }

        public override TaskStepResult SimulateAuthoritativeDual(
            float dt,
            ref SpacewalkStatePacket state,
            bool holderHolding,
            bool holderAimingTool,
            int holderTwistDir,
            bool wrenchAimingTool,
            int wrenchTwistDir,
            bool isTaskActive)
        {
            var res = new TaskStepResult();
            if (!isTaskActive || IsCompleted) return res;

            int curFreq = Mathf.Clamp(state.taskStep, MinPos, MaxPos);
            int curAmp  = Mathf.Clamp(state.taskSubProgress, MinPos, MaxPos);
            int tgtFreq = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxA), MinPos, MaxPos);
            int tgtAmp  = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxB), MinPos, MaxPos);

            // Player 1 (Holder): Twist Left/Right to step Frequency (1..7)
            if (holderAimingTool && holderTwistDir != 0)
            {
                int nextFreq = Mathf.Clamp(curFreq + (holderTwistDir > 0 ? 1 : -1), MinPos, MaxPos);
                if (nextFreq != curFreq)
                {
                    curFreq = nextFreq;
                    state.taskStep = curFreq;
                    state.clickSeq++;
                    res.clickOccurred = true;
                    res.pointsAwarded += 20;
                    if (curFreq == tgtFreq)
                    {
                        state.stepCompleteSeq++;
                        res.stepCompleted = true;
                        res.pointsAwarded += 60;
                    }
                }
            }

            // Player 2 (Wrench): Twist Left/Right to step Amplitude (1..7)
            if (wrenchAimingTool && wrenchTwistDir != 0)
            {
                int nextAmp = Mathf.Clamp(curAmp + (wrenchTwistDir > 0 ? 1 : -1), MinPos, MaxPos);
                if (nextAmp != curAmp)
                {
                    curAmp = nextAmp;
                    state.taskSubProgress = curAmp;
                    state.clickSeq++;
                    res.clickOccurred = true;
                    res.pointsAwarded += 20;
                    if (curAmp == tgtAmp)
                    {
                        state.stepCompleteSeq++;
                        res.stepCompleted = true;
                        res.pointsAwarded += 60;
                    }
                }
            }

            bool matched = (curFreq == tgtFreq) && (curAmp == tgtAmp);
            if (matched)
            {
                state.taskStability = Mathf.Clamp01(state.taskStability + dt / RequiredLockHoldSec);
                if (state.taskStability >= 1f)
                {
                    IsCompleted = true;
                    state.stepCompleteSeq++;
                    res.stepCompleted = true;
                    res.taskCompleted = true;
                    res.pointsAwarded += 300;
                }
            }
            else
            {
                state.taskStability = Mathf.Max(0f, state.taskStability - dt * 0.45f);
            }

            return res;
        }

        public override void ApplyVisuals(in SpacewalkStatePacket state, bool isTaskActive)
        {
            EnsureOscilloscopeTexture();
            float dt = Mathf.Min(0.05f, Time.deltaTime);

            bool done = (state.completedMask & (1 << (int)EVATaskKind.CommsDish)) != 0;
            IsCompleted = done;

            int tgtFreq = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxA > 0.5f ? state.taskAuxA : 5f), MinPos, MaxPos);
            int tgtAmp  = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxB > 0.5f ? state.taskAuxB : 4f), MinPos, MaxPos);
            int curFreq = done ? tgtFreq : Mathf.Clamp(isTaskActive ? state.taskStep : 2, MinPos, MaxPos);
            int curAmp  = done ? tgtAmp  : Mathf.Clamp(isTaskActive ? state.taskSubProgress : 2, MinPos, MaxPos);

            bool freqMatched = done || (curFreq == tgtFreq);
            bool ampMatched  = done || (curAmp == tgtAmp);
            bool bothMatched = freqMatched && ampMatched;

            // Smoothly interpolate dials and physical parabolic dish angle
            float k = 1f - Mathf.Exp(-dt * 10f);
            smoothedFreqStep = Mathf.Lerp(smoothedFreqStep, curFreq, k);
            smoothedAmpStep  = Mathf.Lerp(smoothedAmpStep, curAmp, k);

            // Parabolic dish aims physically to match the players' frequency (yaw) & amplitude (pitch) positions!
            float targetDishYaw   = (smoothedFreqStep - 4f) * 16f;   // -48..+48 deg
            float targetDishPitch = (smoothedAmpStep - 4f) * -7.5f;  // +22.5..-22.5 deg
            smoothedDishYaw   = Mathf.Lerp(smoothedDishYaw, targetDishYaw, k);
            smoothedDishPitch = Mathf.Lerp(smoothedDishPitch, targetDishPitch, k);

            if (dishPivotTransform != null)
            {
                dishPivotTransform.localRotation = Quaternion.Euler(smoothedDishPitch, smoothedDishYaw, 0f);
            }

            // Rotate Frequency & Amplitude rotary dials cleanly across 7 detent angles (-105..+105 deg)
            // with crisp physical finger-press detent motion whenever tuned
            if (!dialBasesCaptured)
            {
                if (frequencyDialTransform != null) freqDialBasePos = frequencyDialTransform.localPosition;
                if (amplitudeDialTransform != null) ampDialBasePos = amplitudeDialTransform.localPosition;
                dialBasesCaptured = true;
            }
            if (isTaskActive && !done && lastFreqStep >= 0 && curFreq != lastFreqStep) freqPressKick = 1f;
            if (isTaskActive && !done && lastAmpStep >= 0 && curAmp != lastAmpStep) ampPressKick = 1f;
            lastFreqStep = curFreq;
            lastAmpStep = curAmp;
            freqPressKick = Mathf.MoveTowards(freqPressKick, 0f, dt * 5.0f);
            ampPressKick = Mathf.MoveTowards(ampPressKick, 0f, dt * 5.0f);

            if (frequencyDialTransform != null)
            {
                float dialDeg = -(smoothedFreqStep - 4f) * 35f;
                float press = Mathf.Sin(freqPressKick * Mathf.PI);
                frequencyDialTransform.localRotation = Quaternion.Euler(press * 4f, 0f, dialDeg);
                frequencyDialTransform.localPosition = freqDialBasePos + new Vector3(0f, 0f, press * 0.015f);
            }
            if (amplitudeDialTransform != null)
            {
                float dialDeg = -(smoothedAmpStep - 4f) * 35f;
                float press = Mathf.Sin(ampPressKick * Mathf.PI);
                amplitudeDialTransform.localRotation = Quaternion.Euler(press * 4f, 0f, dialDeg);
                amplitudeDialTransform.localPosition = ampDialBasePos + new Vector3(0f, 0f, press * 0.015f);
            }

            if (frequencyDialInteractable != null)
            {
                frequencyDialInteractable.SetInteractable(isTaskActive && !done);
                frequencyDialInteractable.promptLabel = $"Frequency {curFreq}/{MaxPos} (Twist L/R)";
            }
            if (amplitudeDialInteractable != null)
            {
                amplitudeDialInteractable.SetInteractable(isTaskActive && !done);
                amplitudeDialInteractable.promptLabel = $"Amplitude {curAmp}/{MaxPos} (Twist L/R)";
            }

            if (frequencyDialRenderer != null)
                frequencyDialRenderer.sharedMaterial = freqMatched && alignedMat != null ? alignedMat : (isTaskActive && misalignedMat != null ? misalignedMat : dialIdleMat);
            if (amplitudeDialRenderer != null)
                amplitudeDialRenderer.sharedMaterial = ampMatched && alignedMat != null ? alignedMat : (isTaskActive && misalignedMat != null ? misalignedMat : dialIdleMat);

            // Redraw live Voices of the Void oscilloscope waveform at ~30 FPS
            scopeRedrawTimer += dt;
            if (scopeRedrawTimer >= 0.033f)
            {
                scopeRedrawTimer = 0f;
                float lockProg = done ? 1f : (isTaskActive ? state.taskStability : 0f);
                RedrawOscilloscope(tgtFreq, tgtAmp, smoothedFreqStep, smoothedAmpStep, bothMatched, lockProg);
            }
        }

        private void RedrawOscilloscope(int tgtFreq, int tgtAmp, float liveFreq, float liveAmp, bool bothMatched, float lockProg)
        {
            if (scopeTex == null || scopePixels == null) return;

            // 1. Fill dark CRT background + subtle oscilloscope graticule grid
            int midY = ScopeHeight / 2 + 4;
            int midX = ScopeWidth / 2;
            for (int y = 0; y < ScopeHeight; y++)
            {
                bool isAxisY = y == midY;
                bool isGridY = (y % 24) == 0;
                int row = y * ScopeWidth;
                for (int x = 0; x < ScopeWidth; x++)
                {
                    if (isAxisY || x == midX) scopePixels[row + x] = ColAxis;
                    else if (isGridY || (x % 28) == 0) scopePixels[row + x] = ColGrid;
                    else scopePixels[row + x] = ColBg;
                }
            }

            // Map discrete 1..7 steps to crisp readable sine frequencies (cycles across screen) & amplitudes (pixels)
            float phase = Time.time * 3.8f;
            float tgtCycles = 1.0f + (tgtFreq - 1) * 0.55f;
            float tgtAmpPx  = 10f + (tgtAmp - 1) * 6.5f;

            float liveCycles = 1.0f + (liveFreq - 1f) * 0.55f;
            float liveAmpPx  = 10f + (liveAmp - 1f) * 6.5f;

            // 2. Draw Target Reference Wave (dashed warm amber sine wave)
            for (int x = 4; x < ScopeWidth - 4; x++)
            {
                if (((x / 4) % 2) == 1 && !bothMatched) continue; // crisp dashed reference line
                float u = (float)x / ScopeWidth;
                float s = Mathf.Sin(u * Mathf.PI * 2f * tgtCycles + phase);
                int py = Mathf.Clamp(Mathf.RoundToInt(midY + s * tgtAmpPx), 16, ScopeHeight - 6);
                PlotThickPixel(x, py, ColTargetWave, 1);
            }

            // 3. Draw Live Player Wave (bright cyan -> emerald green when locked!)
            Color32 liveCol = bothMatched ? ColLockedWave : ColLiveWave;
            for (int x = 4; x < ScopeWidth - 4; x++)
            {
                float u = (float)x / ScopeWidth;
                float s = Mathf.Sin(u * Mathf.PI * 2f * liveCycles + phase);
                int py = Mathf.Clamp(Mathf.RoundToInt(midY + s * liveAmpPx), 16, ScopeHeight - 6);
                PlotThickPixel(x, py, liveCol, bothMatched ? 2 : 1);
            }

            // 4. Bottom signal-lock progress bar inside the oscilloscope screen
            int barX0 = 10;
            int barX1 = ScopeWidth - 10;
            int fillX = Mathf.RoundToInt(Mathf.Lerp(barX0, barX1, Mathf.Clamp01(lockProg)));
            for (int y = 4; y <= 10; y++)
            {
                int row = y * ScopeWidth;
                for (int x = barX0; x <= barX1; x++)
                {
                    scopePixels[row + x] = x <= fillX ? ColLockedWave : ColLockBarBg;
                }
            }

            scopeTex.SetPixels32(scopePixels);
            scopeTex.Apply(false, false);
        }

        private void PlotThickPixel(int cx, int cy, Color32 col, int radius)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                int y = cy + dy;
                if (y < 14 || y >= ScopeHeight - 2) continue;
                int row = y * ScopeWidth;
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int x = cx + dx;
                    if (x < 2 || x >= ScopeWidth - 2) continue;
                    scopePixels[row + x] = col;
                }
            }
        }

        public override Vector3 GetHolderTargetWorldPosition() =>
            frequencyDialInteractable != null ? frequencyDialInteractable.transform.position : transform.position;

        public override Vector3 GetToolTargetWorldPosition() =>
            amplitudeDialInteractable != null ? amplitudeDialInteractable.transform.position : transform.position;

        public override string GetHolderTargetId() => frequencyDialInteractable != null ? frequencyDialInteractable.interactableId : "dish_freq";
        public override string GetToolTargetId() => amplitudeDialInteractable != null ? amplitudeDialInteractable.interactableId : "dish_amp";

        public override string GetHolderObjective(in SpacewalkStatePacket state)
        {
            int cur = Mathf.Clamp(state.taskStep, MinPos, MaxPos);
            int tgt = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxA), MinPos, MaxPos);
            if (cur == tgt) return $"Frequency matched ({cur}/{MaxPos})! Waiting for amplitude lock...";
            return $"Twist L/R on Frequency dial to match wave speed ({cur}/{MaxPos}).";
        }

        public override string GetWrenchObjective(in SpacewalkStatePacket state)
        {
            int cur = Mathf.Clamp(state.taskSubProgress, MinPos, MaxPos);
            int tgt = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxB), MinPos, MaxPos);
            if (cur == tgt) return $"Amplitude matched ({cur}/{MaxPos})! Waiting for frequency lock...";
            return $"Twist L/R on Amplitude dial to match wave height ({cur}/{MaxPos}).";
        }

        public override string GetProgressBadge(in SpacewalkStatePacket state)
        {
            int curF = Mathf.Clamp(state.taskStep, MinPos, MaxPos);
            int curA = Mathf.Clamp(state.taskSubProgress, MinPos, MaxPos);
            return $"F:{curF}/{MaxPos} A:{curA}/{MaxPos}";
        }

        public override string GetGaugeLabel() => SpacewalkLocalization.T("Signal", "Signaali");

        public override int GetRecommendedAIHolderTwistDirection(in SpacewalkStatePacket state)
        {
            int cur = Mathf.Clamp(state.taskStep, MinPos, MaxPos);
            int tgt = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxA), MinPos, MaxPos);
            if (cur < tgt) return 1;
            if (cur > tgt) return -1;
            return 0;
        }

        public override int GetRecommendedAIWrenchTwistDirection(in SpacewalkStatePacket state)
        {
            int cur = Mathf.Clamp(state.taskSubProgress, MinPos, MaxPos);
            int tgt = Mathf.Clamp(Mathf.RoundToInt(state.taskAuxB), MinPos, MaxPos);
            if (cur < tgt) return 1;
            if (cur > tgt) return -1;
            return 0;
        }
    }
}
