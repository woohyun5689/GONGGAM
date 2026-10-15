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

        public VideoClip Clip => backgroundVideo;
        public bool IsPrepared => player != null && player.isPrepared;
        public bool ReadyToStart => backgroundVideo == null || failed || IsPrepared;

        /// <summary>Creates a full-size first sibling behind all other UI children.</summary>
        public void Initialize(Transform parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (image == null)
            {
                var backdrop = new GameObject("Black / Video Background", typeof(RectTransform), typeof(RawImage));
                image = backdrop.GetComponent<RawImage>();
                image.raycastTarget = false;
            }
            image.transform.SetParent(parent, false);
            image.transform.SetAsFirstSibling();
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
            EnsurePrepared();
            UpdateCrop();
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
            return backgroundVideo == null || failed || (IsPrepared && !needsSeek && !seeking);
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
            if (image == null || backgroundVideo == null || failed || !isActiveAndEnabled) return;
            if (player == null)
            {
                var playerObject = new GameObject("Silent Background Video Player");
                playerObject.transform.SetParent(transform, false);
                player = playerObject.AddComponent<VideoPlayer>();
                player.playOnAwake = false;
                player.source = VideoSource.VideoClip;
                player.audioOutputMode = VideoAudioOutputMode.None;
                player.renderMode = VideoRenderMode.RenderTexture;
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
            if (this == null || image == null || preparedPlayer != player) return;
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
            UpdateCrop();
            if (wantsPlayback) ApplyClock();
        }

        private void ApplyClock()
        {
            if (!IsPrepared || requestedTime < 0 || !isActiveAndEnabled) return;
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
                image.color = Color.white;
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
            if (image == null || texture == null || !allowFrames || requestedTime < 0 || !isActiveAndEnabled) return;
            hasFrame = true;
            image.texture = texture;
            image.color = Color.white;
        }

        private void ShowBlack()
        {
            hasFrame = false;
            allowFrames = false;
            if (image == null) return;
            image.texture = null;
            image.color = Color.black;
        }

        private void UpdateCrop()
        {
            if (image == null || texture == null) return;
            var size = image.rectTransform.rect.size;
            if (size.x <= 0 || size.y <= 0) return;
            float viewAspect = size.x / size.y;
            float videoAspect = (float)texture.width / texture.height;
            // Fill the screen without distorting the video, cropping equally from both sides.
            if (videoAspect > viewAspect)
            {
                float width = viewAspect / videoAspect;
                image.uvRect = new Rect((1 - width) * 0.5f, 0, width, 1);
            }
            else
            {
                float height = videoAspect / viewAspect;
                image.uvRect = new Rect(0, (1 - height) * 0.5f, 1, height);
            }
            if (hasFrame) image.color = Color.white;
        }

        private void OnError(VideoPlayer source, string message)
        {
            preparing = false;
            seeking = false;
            failed = true;
            source.Stop();
            ShowBlack();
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
            Canvas.preWillRenderCanvases += UpdateCrop;
        }

        private void OnDisable()
        {
            Canvas.preWillRenderCanvases -= UpdateCrop;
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
            if (image != null) Destroy(image.gameObject);
        }
    }
}
