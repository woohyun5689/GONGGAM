using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Gonggam.Rhythm
{
    /// <summary>Optional, silent local video underneath the play interface. No clip means solid black.</summary>
    [DisallowMultipleComponent]
    public sealed class VideoBackdrop : MonoBehaviour
    {
        [SerializeField, Tooltip("Optional local video. Leave empty for the black play background.")]
        private VideoClip backgroundVideo;
        [SerializeField] private bool loop = true;

        private Image blackBackground;
        private RawImage image;
        private VideoPlayer player;
        private RenderTexture texture;
        private double requestedTime;
        private bool wantsPlayback;
        private bool preparing;
        private bool failed;
        private bool hasFrame;
        private bool allowFrames;
        private bool needsSeek;
        private bool seeking;
        private bool videoEnabled = true;
        private float brightness = 1;
        private Color VideoTint => new Color(brightness, brightness, brightness, 1);

        public VideoClip Clip => backgroundVideo;
        public bool IsPrepared => player != null && player.isPrepared;
        public bool ReadyToStart => !videoEnabled || backgroundVideo == null || failed || IsPrepared;

        public void SetPresentation(bool enabled, float value)
        {
            brightness = float.IsNaN(value) || float.IsInfinity(value) ? 1 : Mathf.Clamp01(value);
            if (videoEnabled != enabled)
            {
                videoEnabled = enabled;
                if (!enabled)
                {
                    StopAndClear();
                    ReleaseTexture();
                }
                else EnsurePrepared();
            }
            if (image != null && image.texture != null) image.color = VideoTint;
        }

        /// <summary>Creates a full-size first sibling behind all other UI children.</summary>
        public void Initialize(Transform parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (image == null)
            {
                var surface = new GameObject("Letterboxed Video Background", typeof(RectTransform), typeof(Image));
                blackBackground = surface.GetComponent<Image>();
                blackBackground.color = Color.black;
                blackBackground.raycastTarget = false;
                var backdrop = new GameObject("Black / Video Background", typeof(RectTransform), typeof(RawImage));
                image = backdrop.GetComponent<RawImage>();
                image.raycastTarget = false;
                image.transform.SetParent(surface.transform, false);
            }
            blackBackground.transform.SetParent(parent, false);
            blackBackground.transform.SetAsFirstSibling();
            var surfaceRect = blackBackground.rectTransform;
            surfaceRect.anchorMin = Vector2.zero;
            surfaceRect.anchorMax = Vector2.one;
            surfaceRect.offsetMin = surfaceRect.offsetMax = Vector2.zero;
            var rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            ShowBlack();
            EnsurePrepared();
        }

        /// <summary>Changes the optional local video without changing the gameplay audio.</summary>
        public void SetClip(VideoClip clip)
        {
            if (backgroundVideo == clip && !failed) return;
            StopAndClear();
            backgroundVideo = clip;
            failed = false;
            if (player != null) player.clip = clip;
            ReleaseTexture();
            EnsurePrepared();
        }

        /// <summary>Resets the background for a new song; negative countdown times remain black.</summary>
        public void Restart()
        {
            requestedTime = 0;
            wantsPlayback = false;
            needsSeek = true;
            if (player != null && player.isPlaying) player.Pause();
            ShowBlack();
            EnsurePrepared();
        }

        /// <summary>Call every frame with the gameplay song clock, including its countdown.</summary>
        public void Synchronize(double songTime, bool playing)
        {
            if (double.IsNaN(songTime) || double.IsInfinity(songTime)) return;
            requestedTime = songTime;
            wantsPlayback = playing;
            if (!videoEnabled) return;
            EnsurePrepared();
            UpdateLetterbox();
            if (!IsPrepared) return;
            if (songTime < 0)
            {
                if (player.isPlaying) player.Pause();
                needsSeek = true;
                ShowBlack();
                return;
            }
            ApplyClock();
        }

        /// <summary>Prepares a preview's first frame before its separate music source starts.</summary>
        public bool PrepareAt(double songTime)
        {
            Synchronize(songTime, false);
            return !videoEnabled || backgroundVideo == null || failed || (IsPrepared && !needsSeek && !seeking);
        }

        public void Pause()
        {
            wantsPlayback = false;
            if (player != null) player.Pause();
        }

        public void Resume(double songTime)
        {
            needsSeek = true;
            Synchronize(songTime, true);
        }

        public void StopAndClear()
        {
            wantsPlayback = false;
            requestedTime = 0;
            needsSeek = true;
            preparing = false;
            seeking = false;
            if (player != null) player.Stop();
            ShowBlack();
        }

        private void EnsurePrepared()
        {
            if (!videoEnabled || image == null || backgroundVideo == null || failed || !isActiveAndEnabled) return;
            if (player == null)
            {
                var playerObject = new GameObject("Silent Background Video Player");
                playerObject.transform.SetParent(transform, false);
                player = playerObject.AddComponent<VideoPlayer>();
                player.playOnAwake = false;
                player.source = VideoSource.VideoClip;
                player.audioOutputMode = VideoAudioOutputMode.None;
                player.renderMode = VideoRenderMode.RenderTexture;
                // The UI applies the source display aspect; retain all source pixels in the target.
                player.aspectRatio = VideoAspectRatio.Stretch;
                player.timeReference = VideoTimeReference.ExternalTime;
                player.timeUpdateMode = VideoTimeUpdateMode.DSPTime;
                player.waitForFirstFrame = true;
                player.skipOnDrop = true;
                player.sendFrameReadyEvents = true;
                player.prepareCompleted += OnPrepared;
                player.seekCompleted += OnSeekCompleted;
                player.frameReady += OnFrameReady;
                player.errorReceived += OnError;
            }
            if (player.isPrepared || preparing) return;
            player.clip = backgroundVideo;
            player.isLooping = loop;
            needsSeek = true;
            preparing = true;
            player.Prepare();
        }

        private void OnPrepared(VideoPlayer preparedPlayer)
        {
            preparing = false;
            if (this == null || failed || !videoEnabled || image == null || preparedPlayer != player) return;
            ReleaseTexture();
            // Limit background memory use while retaining the source aspect ratio.
            double scale = Math.Min(1.0, 1920.0 / Math.Max(1u, Math.Max(player.width, player.height)));
            int width = Math.Max(1, (int)(player.width * scale));
            int height = Math.Max(1, (int)(player.height * scale));
            texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "Rhythm Background Video",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.Create();
            Graphics.Blit(Texture2D.blackTexture, texture);
            player.targetTexture = texture;
            UpdateLetterbox();
            if (wantsPlayback) ApplyClock();
        }

        private void ApplyClock()
        {
            if (failed || !videoEnabled || !IsPrepared || requestedTime < 0 || !isActiveAndEnabled) return;
            double time = Math.Max(0, requestedTime);
            if (player.length > 0)
                time = loop ? time % player.length : Math.Min(time, Math.Max(0, player.length - 0.001));
            player.externalReferenceTime = time;
            if (seeking) return;
            if (needsSeek)
            {
                // Avoid seeking an already prepared first frame back to zero before its first Play.
                needsSeek = false;
                if (player.canSetTime && Math.Abs(player.time - time) > 0.05)
                {
                    seeking = true;
                    player.time = time;
                    return;
                }
            }
            if (wantsPlayback)
            {
                allowFrames = true;
                // Bind the initialized target at playback start, including an already prepared frame.
                image.texture = texture;
                image.color = VideoTint;
                if (!player.isPlaying) player.Play();
            }
            else if (player.isPlaying) player.Pause();
        }

        private void OnSeekCompleted(VideoPlayer source)
        {
            if (source == player) seeking = false;
        }

        private void OnFrameReady(VideoPlayer source, long frame)
        {
            if (source != player || failed || !videoEnabled || image == null || texture == null || !allowFrames || requestedTime < 0 || !isActiveAndEnabled) return;
            hasFrame = true;
            image.texture = texture;
            image.color = VideoTint;
        }

        private void ShowBlack()
        {
            hasFrame = false;
            allowFrames = false;
            if (image == null) return;
            image.texture = null;
            image.color = Color.black;
        }

        private void UpdateLetterbox()
        {
            if (image == null || blackBackground == null || texture == null) return;
            var size = blackBackground.rectTransform.rect.size;
            if (size.x <= 0 || size.y <= 0) return;
            float viewAspect = size.x / size.y;
            float videoAspect = player != null && player.width > 0 && player.height > 0
                ? (float)player.width / player.height : (float)texture.width / texture.height;
            if (player != null && player.pixelAspectRatioNumerator > 0 && player.pixelAspectRatioDenominator > 0)
                videoAspect *= (float)player.pixelAspectRatioNumerator / player.pixelAspectRatioDenominator;
            // Fit the entire source inside the black surface without cropping or stretching.
            var rect = image.rectTransform;
            if (videoAspect > viewAspect)
            {
                float height = viewAspect / videoAspect;
                rect.anchorMin = new Vector2(0, (1 - height) * 0.5f);
                rect.anchorMax = new Vector2(1, (1 + height) * 0.5f);
            }
            else
            {
                float width = videoAspect / viewAspect;
                rect.anchorMin = new Vector2((1 - width) * 0.5f, 0);
                rect.anchorMax = new Vector2((1 + width) * 0.5f, 1);
            }
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            image.uvRect = new Rect(0, 0, 1, 1);
            if (hasFrame) image.color = VideoTint;
        }

        private void OnError(VideoPlayer source, string message)
        {
            if (source != player) return;
            UseBlackFallback(message);
        }

        internal void UseBlackFallback(string message)
        {
            if (failed) return;
            preparing = false;
            seeking = false;
            failed = true;
            wantsPlayback = false;
            if (player != null) player.Stop();
            ShowBlack();
            ReleaseTexture();
            Debug.LogWarning("Background video could not play; keeping the black background. " + message, this);
        }

        private void ReleaseTexture()
        {
            if (player != null) player.targetTexture = null;
            if (image != null) image.texture = null;
            if (texture == null) return;
            texture.Release();
            Destroy(texture);
            texture = null;
        }

        private void OnEnable()
        {
            // Keep the last visible frame fitted when a window is resized on
            // the results screen, where the playback clock is no longer updated.
            Canvas.preWillRenderCanvases += UpdateLetterbox;
        }

        private void OnDisable()
        {
            Canvas.preWillRenderCanvases -= UpdateLetterbox;
            if (player != null && player.isActiveAndEnabled) player.Pause();
        }

        private void OnDestroy()
        {
            if (player != null)
            {
                player.prepareCompleted -= OnPrepared;
                player.seekCompleted -= OnSeekCompleted;
                player.frameReady -= OnFrameReady;
                player.errorReceived -= OnError;
                player.Stop();
            }
            ReleaseTexture();
            if (player != null) Destroy(player.gameObject);
            if (blackBackground != null) Destroy(blackBackground.gameObject);
        }
    }
}
