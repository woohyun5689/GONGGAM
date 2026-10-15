using UnityEngine;

namespace Gonggam.Rhythm
{
    public enum MenuCharacterMood { Listening, Selection, Loading, Results, Settings }

    /// <summary>Five independently posed pieces of the original seated artwork.</summary>
    public sealed class MenuCharacterView
    {
        private const float SourceWidth = 2172;
        private const float SourceHeight = 724;
        // The cuts sit in transparent gaps. Each foot keeps its original place in the composition.
        private static readonly Rect[] SourceBounds =
        {
            new Rect(0, 310, 400, 374),
            new Rect(400, 270, 390, 414),
            new Rect(790, 100, 610, 584),
            new Rect(1400, 290, 390, 394),
            new Rect(1790, 320, 382, 364)
        };
        private static readonly string[] Names = { "Green", "Blue", "Ivory", "Pink", "Yellow" };
        private readonly CharacterArtworkGraphic[] artwork = new CharacterArtworkGraphic[5];
        private readonly Vector2 sourcePixelScale;
        private float reactionAt = float.NegativeInfinity;
        private float listeningVolume = 0.7f;

        public RectTransform Root { get; }
        public MenuCharacterMood Mood { get; }
        public float Elapsed { get; private set; }
        public int CharacterCount => artwork.Length;

        public MenuCharacterView(Transform parent, Texture2D texture, Rect bounds, MenuCharacterMood mood)
        {
            Mood = mood;
            Root = At("Menu characters", parent, bounds);
            var pixelScale = new Vector2(bounds.width / SourceWidth, bounds.height / SourceHeight);
            sourcePixelScale = new Vector2(texture.width / SourceWidth, texture.height / SourceHeight);
            for (int i = 0; i < artwork.Length; i++)
            {
                Rect source = SourceBounds[i];
                Rect target = new Rect(source.x * pixelScale.x, source.y * pixelScale.y,
                    source.width * pixelScale.x, source.height * pixelScale.y);
                var graphic = At(Names[i] + " character", Root, target).gameObject.AddComponent<CharacterArtworkGraphic>();
                graphic.Texture = texture;
                // Unity may import the atlas below its native resolution. UVs still address the same art.
                graphic.SourceRect = new Rect(source.x / SourceWidth * texture.width,
                    source.y / SourceHeight * texture.height, source.width / SourceWidth * texture.width,
                    source.height / SourceHeight * texture.height);
                graphic.raycastTarget = false;
                artwork[i] = graphic;
            }
            SetElapsedTime(0);
        }

        public CharacterArtworkGraphic CharacterAt(int index) =>
            index >= 0 && index < artwork.Length ? artwork[index] : null;

        public void Tick(float deltaTime) => SetElapsedTime(Elapsed + Mathf.Max(0, deltaTime));

        /// <summary>Deterministic sampling also used by the animation preview.</summary>
        public void SetElapsedTime(float elapsed)
        {
            Elapsed = Mathf.Max(0, elapsed);
            for (int i = 0; i < artwork.Length; i++)
            {
                CharacterPose pose = EvaluatePose(i, Mood, Elapsed, Elapsed - reactionAt, listeningVolume);
                pose.Lift *= sourcePixelScale.y;
                pose.Arms *= sourcePixelScale.y;
                pose.Tip *= sourcePixelScale.x;
                artwork[i].Pose = pose;
            }
        }

        public void ReactToSelection()
        {
            if (Mood == MenuCharacterMood.Selection) reactionAt = Elapsed;
        }

        public void Celebrate()
        {
            if (Mood == MenuCharacterMood.Results) reactionAt = Elapsed;
        }

        public void SetListeningVolume(float volume, bool react = false)
        {
            listeningVolume = Mathf.Clamp01(volume);
            // Slider drags may emit every frame; allow a nod to finish before the next one.
            if (react && Mood == MenuCharacterMood.Settings && Elapsed - reactionAt >= 0.45f)
                reactionAt = Elapsed;
        }

        /// <summary>Motion in source pixels; identity and composition remain in the original artwork.</summary>
        public static CharacterPose EvaluatePose(int index, MenuCharacterMood mood, float elapsed,
            float reactionElapsed = float.PositiveInfinity, float volume = 0.7f)
        {
            index = Mathf.Clamp(index, 0, 4);
            elapsed = Mathf.Max(0, elapsed);
            float weight = index == 2 ? 0.62f : index == 3 ? 1.08f : 1;
            float phase = elapsed * (Mathf.PI * 2 / (3.1f + index * 0.16f)) + index * 0.72f;
            float breath = (1 - Mathf.Cos(phase)) * 0.5f;
            float listening = mood == MenuCharacterMood.Settings ? Mathf.Lerp(0.45f, 1, Mathf.Clamp01(volume)) : 1;
            var pose = CharacterPose.Rest;
            pose.ScaleX += breath * 0.004f * weight * listening;
            pose.ScaleY -= breath * 0.007f * weight * listening;
            pose.Lean = Mathf.Sin(phase * 0.8f) * 0.38f * weight * listening;
            pose.Tip = Mathf.Sin(phase - 0.3f) * 2 * weight * listening;

            if (mood == MenuCharacterMood.Loading)
            {
                float local = Mathf.Repeat(elapsed, 1.9f) - index * 0.18f;
                AddBounce(ref pose, local, 0.46f, 8 * weight);
            }
            else if (mood == MenuCharacterMood.Selection)
                AddBounce(ref pose, reactionElapsed - index * 0.035f, 0.4f, 6 * weight);
            else if (mood == MenuCharacterMood.Results)
            {
                float local = reactionElapsed - index * 0.07f;
                AddBounce(ref pose, local, 0.56f, 13 * weight);
                pose.Arms = Pulse(local, 0.56f) * 3 * weight;
            }
            else if (mood == MenuCharacterMood.Settings)
            {
                float nod = Pulse(reactionElapsed - index * 0.025f, 0.34f);
                pose.ScaleY -= nod * 0.01f * weight;
                pose.ScaleX += nod * 0.006f * weight;
                pose.Tip += nod * 2 * weight;
            }
            return pose;
        }

        private static void AddBounce(ref CharacterPose pose, float time, float duration, float height)
        {
            if (time < 0 || time >= duration) return;
            float t = time / duration;
            // A quiet preparation, one short lift, then a soft landing; no oscillating after-bounce.
            float preparation = Pulse(t, 0.2f);
            float flight = Pulse(t - 0.2f, 0.6f);
            float landing = Pulse(t - 0.8f, 0.2f);
            pose.Lift += flight * height;
            pose.ScaleY += flight * 0.008f - (preparation + landing) * 0.016f;
            pose.ScaleX += (preparation + landing) * 0.009f - flight * 0.004f;
        }

        private static float Pulse(float time, float duration)
        {
            if (time <= 0 || time >= duration) return 0;
            float sine = Mathf.Sin(time / duration * Mathf.PI);
            return sine * sine;
        }

        private static RectTransform At(string name, Transform parent, Rect bounds)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(bounds.x, -bounds.y);
            rect.sizeDelta = bounds.size;
            return rect;
        }
    }
}
