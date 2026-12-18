using System;
using System.Collections.Generic;
using UnityEngine;

namespace Spacewalk
{
    // The launcher and wrist use different layouts but share the same actions and counter.
    internal sealed class OrbitControls
    {
        private readonly SpacewalkGameManager gameManager;
        private readonly Dictionary<int, VRGazeButton> orbitSpeedButtons = new Dictionary<int, VRGazeButton>();

        private readonly PixelLabel orbitSpeedLabel;
        private float counterStart, counterTarget, counterValue, counterElapsed;
        private int displayedHundredths;
        // Match the crew console's 27,600 km/h at normal playback.
        private const float OrbitKmPerSecond = 27600f / 3600f;
        private const float CounterDuration = 0.65f;

        public OrbitControls(SpacewalkGameManager manager, PixelLabel speedLabel,
            Func<int, string, string, Action, VRGazeButton> createButton)
        {
            gameManager = manager;
            orbitSpeedLabel = speedLabel;
            int index = 0;
            foreach (int speed in new[] { 1, 4, 16 })
            {
                orbitSpeedButtons[speed] = createButton(index++, $"Btn_OrbitSpeed_{speed}x", $"{speed}×",
                    () => gameManager?.SetOrbitalTimeScale(speed));
            }
            createButton(index, "Btn_OrbitSkip12h", SpacewalkLocalization.T("Skip 12h", "Ohita 12h"),
                () => gameManager?.SkipOrbitalTimeHours(12f));
            Sync();
        }

        // Reopening the lobby or changing language starts at the actual speed.
        public void Sync()
        {
            counterValue = counterTarget = gameManager != null ? gameManager.OrbitalTimeScale : 1f;
            counterElapsed = CounterDuration;
            displayedHundredths = -1;
            RefreshOrbitSpeedHighlights();
            DrawOrbitSpeed();
        }

        public void Tick(float dt)
        {
            if (gameManager == null) return;
            float speed = gameManager.OrbitalTimeScale;
            if (speed != counterTarget)
            {
                // A new selection can reverse the counter before it finishes.
                counterStart = counterValue;
                counterTarget = speed;
                counterElapsed = 0f;
                RefreshOrbitSpeedHighlights();
            }
            if (counterElapsed >= CounterDuration) return;

            counterElapsed = Mathf.Min(CounterDuration, counterElapsed + dt);
            counterValue = Mathf.SmoothStep(counterStart, counterTarget, counterElapsed / CounterDuration);
            DrawOrbitSpeed();
        }

        private void DrawOrbitSpeed()
        {
            int hundredths = Mathf.RoundToInt(counterValue * OrbitKmPerSecond * 100f);
            if (hundredths == displayedHundredths) return;
            displayedHundredths = hundredths;
            char separator = SpacewalkLocalization.IsFinnish ? ',' : '.';
            orbitSpeedLabel.SetText($"{hundredths / 100}{separator}{hundredths % 100:00} km/s");
        }

        private void RefreshOrbitSpeedHighlights()
        {
            foreach (var kv in orbitSpeedButtons)
                kv.Value.SetSelected(kv.Key == counterTarget);
        }
    }
}
