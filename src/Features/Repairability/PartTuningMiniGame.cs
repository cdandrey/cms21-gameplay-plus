using System;
using UnityEngine;
using UnityEngine.UI;

namespace Cms21GameplayPlus
{
    internal sealed class PartTuningMiniGame
    {
        private const float SweepDurationSeconds = 0.8f;
        private static readonly Color NormalColor = new Color(1f, 0.957f, 0f, 1f);
        private static readonly Color PerfectColor = new Color(0.25f, 0.9f, 1f, 1f);
        private static readonly Color QualityColor = new Color(0.2f, 0.95f, 0.1f, 1f);

        private readonly RectTransform cursor;
        private readonly Image[] bars;
        private readonly Vector3 idleCursorPosition;
        private bool isRunning;
        private float position;
        private float elapsed;
        private int currentIndex;

        internal PartTuningMiniGame(RectTransform cursor, Image[] bars)
        {
            this.cursor = cursor;
            this.bars = bars;
            idleCursorPosition = cursor != null ? cursor.localPosition : Vector3.zero;
        }

        internal void Start()
        {
            if (isRunning || cursor == null || bars == null || bars.Length < 3)
                throw new InvalidOperationException("Tuning visuals are unavailable.");
            for (int index = 0; index < bars.Length; index++) {
                if (bars[index] == null)
                    throw new InvalidOperationException("Tuning bar is missing: " + index);
            }

            int blue = UnityEngine.Random.Range(0, bars.Length);
            int green1 = UnityEngine.Random.Range(0, bars.Length - 1);
            if (green1 >= blue)
                green1++;
            int green2 = UnityEngine.Random.Range(0, bars.Length - 2);
            int first = Mathf.Min(blue, green1);
            int second = Mathf.Max(blue, green1);
            if (green2 >= first)
                green2++;
            if (green2 >= second)
                green2++;

            for (int index = 0; index < bars.Length; index++) {
                Image image = bars[index];
                image.color = index == blue ? PerfectColor
                    : (index == green1 || index == green2
                        ? QualityColor : NormalColor);
                image.canvasRenderer.SetColor(Color.white);
            }
            position = 0f;
            elapsed = 0f;
            currentIndex = 0;
            cursor.localPosition = idleCursorPosition;
            SnapCursorToSegment(currentIndex);
            isRunning = true;
        }

        internal void Update()
        {
            if (!isRunning)
                return;
            float delta = Time.deltaTime;
            elapsed += delta;
            position = Mathf.PingPong(elapsed * (bars.Length - 1) / SweepDurationSeconds,
                bars.Length - 1);
            currentIndex = Mathf.Clamp(Mathf.RoundToInt(position), 0,
                bars.Length - 1);
            SnapCursorToSegment(currentIndex);
        }

        private void SnapCursorToSegment(int index)
        {
            Transform parent = cursor.parent;
            RectTransform bar = bars[index].rectTransform;
            float targetX = parent.InverseTransformPoint(
                bar.TransformPoint(bar.rect.center)).x;
            float cursorCenterX = parent.InverseTransformPoint(
                cursor.TransformPoint(cursor.rect.center)).x;
            float centerOffset = cursorCenterX - cursor.localPosition.x;
            cursor.localPosition = new Vector3(targetX - centerOffset,
                idleCursorPosition.y, idleCursorPosition.z);
        }

        internal bool Finish(out int index, out Color color)
        {
            index = -1;
            color = Color.white;
            if (!isRunning)
                return false;
            index = currentIndex;
            color = bars[index].color;
            bool hasMoved = elapsed > 0f;
            Cancel();
            return hasMoved;
        }

        internal void Cancel()
        {
            isRunning = false;
            position = 0f;
            currentIndex = 0;
            if (cursor != null)
                cursor.localPosition = idleCursorPosition;
        }
    }
}
