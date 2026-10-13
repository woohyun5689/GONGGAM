using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Gonggam.Rhythm
{
    public enum PlayState { Ready, Playing, Paused, Results, Loading }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(VideoBackdrop))]
    public sealed class RhythmGameController : MonoBehaviour
    {
        [SerializeField] private SongChart song;
        [SerializeField] private SongChart[] songLibrary = Array.Empty<SongChart>();
        [SerializeField, Range(0, 1)] private float musicVolume = 0.7f;
        [Tooltip("Volume of successful note hits. Set to 0 to mute hit sounds.")]
        [SerializeField, Range(0, 1)] private float hitSoundVolume = 0.45f;
        [Tooltip("Positive values compensate for late input, in milliseconds.")]
        [SerializeField, Range(-200, 200)] private float inputOffsetMs;
        private readonly Key[] keys = { Key.D, Key.F, Key.Space, Key.J, Key.K };
        private ReferencePlayfieldView view;
        private VideoBackdrop backdrop;
        private AudioSource source;
        private HitSoundPlayer hitSounds;
        private AudioClip generatedClip;
        private ChartNote[] chart;
        private double startDsp, pausedTime;
        private float approach, duration;
        private string trackTitle, bestKey;
        private bool configured;
        private UnityEngine.Video.VideoClip defaultBackground;
        private Coroutine pendingStart;
        private InputAction touchPress;
        private readonly Dictionary<TouchControl, int> heldTouches = new Dictionary<TouchControl, int>();
        private int nextTouchPointer = 1;
        private InputAction touchPosition;
        public SongChart SelectedSong => song;
        public int SongCount => songLibrary.Length;
        public int SelectedSongIndex => Array.IndexOf(songLibrary, song);
        public bool HasChart => chart != null && chart.Length > 0;

        public PlayState State { get; private set; } = PlayState.Ready;
        public RhythmSession Session { get; private set; }
        public double SongTime => State == PlayState.Paused ? pausedTime : AudioSettings.dspTime - startDsp;

        private void Awake()
        {
            Application.targetFrameRate = 120;
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.volume = musicVolume;
            source.spatialBlend = 0;
            source.ignoreListenerPause = true;
            hitSounds = new HitSoundPlayer(transform);
            view = new ReferencePlayfieldView(this, transform);
            backdrop = GetComponent<VideoBackdrop>();
            if (backdrop == null) backdrop = gameObject.AddComponent<VideoBackdrop>();
            backdrop.Initialize(view.Canvas.transform);
            defaultBackground = backdrop.Clip;
            if (song == null && songLibrary.Length > 0) song = songLibrary[0];
            ConfigureSong();
            // Each finger reaches gameplay independently of transparent UI graphics and UI update order.
            touchPress = new InputAction("Rhythm lane touch", InputActionType.PassThrough, "<Touchscreen>/touch*/press");
            touchPress.performed += OnTouchPress;
            touchPosition = new InputAction("Rhythm hold movement", InputActionType.PassThrough, "<Touchscreen>/touch*/position");
            touchPosition.performed += OnTouchPosition;
        }

        private void OnEnable()
        {
            touchPress?.Enable();
            touchPosition?.Enable();
        }

        private void OnDisable()
        {
            PauseSong();
            touchPress?.Disable();
            touchPosition?.Disable();
            heldTouches.Clear();
            hitSounds?.Stop();
        }

        private void OnTouchPress(InputAction.CallbackContext context)
        {
            if (!(context.control.parent is TouchControl touch)) return;
            if (context.ReadValue<float>() < 0.5f)
            {
                if (heldTouches.TryGetValue(touch, out int pointer))
                {
                    MovePointer(pointer, touch.position.ReadValue());
                    EndPointer(pointer);
                }
                heldTouches.Remove(touch);
                return;
            }
            if (heldTouches.ContainsKey(touch) || touch.phase.ReadValue() != UnityEngine.InputSystem.TouchPhase.Began) return;
            int id = nextTouchPointer++;
            heldTouches.Add(touch, id);
            BeginPointer(id, touch.position.ReadValue());
        }

        private void OnTouchPosition(InputAction.CallbackContext context)
        {
            if (context.control.parent is TouchControl touch && heldTouches.TryGetValue(touch, out int pointer))
                MovePointer(pointer, touch.position.ReadValue());
        }

        private double InputTime => SongTime - inputOffsetMs / 1000.0;

        public void BeginPointer(int pointer, Vector2 screenPoint)
        {
            if (State == PlayState.Playing) Session?.Press(pointer, view.LanePositionAtScreenPoint(screenPoint), InputTime);
        }

        public void MovePointer(int pointer, Vector2 screenPoint)
        {
            if (State == PlayState.Playing) Session?.Move(pointer, view.LanePositionAtScreenPoint(screenPoint), InputTime);
        }

        public void EndPointer(int pointer)
        {
            if (State == PlayState.Playing) Session?.Release(pointer, InputTime);
        }

        private void ConfigureSong()
        {
            configured = false;
            source.Stop();
            hitSounds.Stop();
            backdrop.StopAndClear();
            Session = null;
            State = PlayState.Ready;
            try
            {
                if (song != null && song.music == null) throw new ArgumentException("Assign an AudioClip to the Song Chart.");
                var notes = song != null ? song.notes : DemoSong.CreateChart();
                // Registered songs can play as music/video previews until their charts are authored.
                var validation = notes != null && notes.Count == 0 ? null : new RhythmSession(notes);
                chart = new ChartNote[validation != null ? validation.TotalNotes : 0];
                for (int i = 0; i < chart.Length; i++) chart[i] = validation.GetNote(i);
                approach = song != null ? Mathf.Max(0.5f, song.approachSeconds) : 1.8f;
                trackTitle = song != null ? song.title : "NEON STEPS";
                string artist = song != null ? song.artist : "Original synth demo / 120 BPM";
                bestKey = "Gonggam.Best." + (song != null ? song.songId : "neon-steps-v1");
                if (song == null && generatedClip == null) generatedClip = DemoSong.CreateAudio();
                source.clip = song != null ? song.music : generatedClip;
                backdrop.SetClip(song != null ? song.backgroundVideo : defaultBackground);
                duration = Mathf.Max(source.clip.length, validation != null ? validation.LastNoteTime + 1 : 0);
                view.CreateNotes(chart);
                configured = true;
                view.ShowReady(trackTitle, artist, PlayerPrefs.GetInt(bestKey, 0), duration);
            }
            catch (ArgumentException exception)
            {
                view.ShowError(exception.Message);
                Debug.LogError(exception.Message, this);
            }
        }

        public void StartSong()
        {
            if (!configured || State == PlayState.Loading) return;
            source.Stop();
            hitSounds.Stop();
            backdrop.Restart();
            if (!backdrop.ReadyToStart)
            {
                State = PlayState.Loading;
                view.ShowLoading(trackTitle);
                pendingStart = StartCoroutine(WaitForVideo());
                return;
            }
            BeginPlayback();
        }

        private IEnumerator WaitForVideo()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (!backdrop.ReadyToStart && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            pendingStart = null;
            if (!backdrop.ReadyToStart)
            {
                State = PlayState.Ready;
                view.ShowError("Video is still loading. Select the song again to retry.");
                yield break;
            }
            BeginPlayback();
        }

        private void BeginPlayback()
        {
            source.Stop();
            Session = HasChart ? new RhythmSession(chart) : null;
            if (Session != null) Session.Judged += OnJudged;
            startDsp = AudioSettings.dspTime + Math.Max(3, approach);
            source.timeSamples = 0;
            source.PlayScheduled(startDsp);
            State = PlayState.Playing;
            view.BeginRun(Session);
            backdrop.Restart();
        }

        private void OnJudged(HitResult result)
        {
            view.ShowJudgement(result, Session);
            if (State == PlayState.Playing) hitSounds.Play(result.Judgement, hitSoundVolume);
        }

        public void ChangeSong(int direction)
        {
            if (songLibrary.Length < 2 || State != PlayState.Ready) return;
            int index = (SelectedSongIndex + (direction < 0 ? -1 : 1) + songLibrary.Length) % songLibrary.Length;
            song = songLibrary[index];
            ConfigureSong();
        }

        public void ReturnToSelection()
        {
            if (pendingStart != null) StopCoroutine(pendingStart);
            pendingStart = null;
            ConfigureSong();
        }

        public void PressLane(int lane)
        {
            if (State == PlayState.Playing && lane >= 0 && lane < 5)
                Session?.TryHit(lane, SongTime - inputOffsetMs / 1000.0);
        }

        private void Update()
        {
            RefreshLayout();
            if (!configured) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && State == PlayState.Ready)
            {
                if (keyboard.leftArrowKey.wasPressedThisFrame) ChangeSong(-1);
                if (keyboard.rightArrowKey.wasPressedThisFrame) ChangeSong(1);
            }
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) TogglePause();
            if (keyboard != null && keyboard.enterKey.wasPressedThisFrame)
            {
                if (State == PlayState.Paused) ResumeSong();
                else if (State == PlayState.Ready || State == PlayState.Results) StartSong();
            }
            if (State == PlayState.Playing)
            {
                if (keyboard != null)
                    for (int lane = 0; lane < 5; lane++)
                        if (keyboard[keys[lane]].wasPressedThisFrame) PressLane(lane);
                double time = SongTime;
                foreach (var contact in heldTouches)
                    if (contact.Key.press.isPressed) MovePointer(contact.Value, contact.Key.position.ReadValue());
                // Desktop equivalent: keep the key beneath the moving path held, handing
                // over to the neighbouring key as the ribbon crosses a lane boundary.
                if (Session != null)
                    for (int lane = 0; lane < 5; lane++)
                    {
                        int pointer = -100 - lane;
                        float target = Session.PointerTarget(pointer, InputTime);
                        if (float.IsNaN(target)) continue;
                        int key = Mathf.Clamp(Mathf.RoundToInt(target), 0, 4);
                        Session.Move(pointer, keyboard != null && keyboard[keys[key]].isPressed ? target : float.NaN, InputTime);
                    }
                Session?.Advance(time - inputOffsetMs / 1000.0);
                RenderNotes(time);
                backdrop.Synchronize(time, true);
                if (time >= duration && (Session == null || Session.Complete)) FinishSong();
            }
            else if (State == PlayState.Paused)
            {
                RenderNotes(pausedTime);
                backdrop.Synchronize(pausedTime, false);
            }
            view.Tick(State == PlayState.Playing);
        }

        private void RefreshLayout() => view?.RefreshLayout();
        private void RenderNotes(double time) => view.RenderNotes(Session, time, approach);

        public void TogglePause()
        {
            if (State == PlayState.Playing) PauseSong();
            else if (State == PlayState.Paused) ResumeSong();
        }

        public void PauseSong()
        {
            if (State != PlayState.Playing) return;
            pausedTime = SongTime;
            Session?.SuspendHolds();
            hitSounds.Stop();
            if (pausedTime < 0) source.Stop();
            else source.Pause();
            State = PlayState.Paused;
            backdrop.Pause();
            view.ShowPause(trackTitle);
        }

        public void ResumeSong()
        {
            if (State != PlayState.Paused) return;
            startDsp = AudioSettings.dspTime - pausedTime;
            if (pausedTime < 0) source.PlayScheduled(startDsp);
            else source.UnPause();
            State = PlayState.Playing;
            Session?.ResumeHolds(InputTime);
            backdrop.Resume(pausedTime);
            view.HideMenu();
        }

        private void FinishSong()
        {
            State = PlayState.Results;
            source.Stop();
            hitSounds.Stop();
            backdrop.StopAndClear();
            if (Session == null)
            {
                view.ShowPreviewComplete(trackTitle);
                return;
            }
            int best = Mathf.Max(Session.Score, PlayerPrefs.GetInt(bestKey, 0));
            PlayerPrefs.SetInt(bestKey, best);
            PlayerPrefs.Save();
            view.ShowResults(Session, best);
        }

        private void OnApplicationPause(bool paused) { if (paused) PauseSong(); }
        private void OnApplicationFocus(bool focused) { if (!focused) PauseSong(); }
        private void OnDestroy()
        {
            touchPress?.Dispose();
            touchPosition?.Dispose();
            hitSounds?.Dispose();
            view?.Dispose();
            if (generatedClip != null) Destroy(generatedClip);
        }
    }
}
