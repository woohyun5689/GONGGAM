using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Gonggam.Rhythm
{
    public enum PlayState { Ready, Playing, Paused, Results, Loading, Title, Settings }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(VideoBackdrop))]
    public sealed class RhythmGameController : MonoBehaviour
    {
        public const string InputOffsetPreferenceKey = "Gonggam.InputOffsetMs";
        [SerializeField] private SongChart song;
        [SerializeField] private SongChart[] songLibrary = Array.Empty<SongChart>();
        [SerializeField, Range(0, 1)] private float musicVolume = 0.7f;
        [Tooltip("Volume of successful note hits. Set to 0 to mute hit sounds.")]
        [SerializeField, Range(0, 1)] private float hitSoundVolume = 0.65f;
        [Tooltip("Positive values compensate for late input, in milliseconds.")]
        [SerializeField, Range(-TimingCalibration.MaxOffsetMs, TimingCalibration.MaxOffsetMs)] private float inputOffsetMs;
        [Tooltip("Minimum time for loading between screens. Zero disables decorative menu transitions.")]
        [SerializeField, Range(0, 2)] private float sceneTransitionSeconds = 0.45f;
        private readonly Key[] keys = { Key.D, Key.F, Key.Space, Key.J, Key.K };
        private ReferencePlayfieldView view;
        private VideoFirstMenuView menus;
        private SceneTransitionView transition;
        private VideoBackdrop backdrop;
        private AudioSource source;
        private HitSoundPlayer hitSounds;
        private AudioClip generatedClip;
        private ChartNote[] chart;
        private double startDsp, pausedTime;
        private float approach, duration;
        private string trackTitle, bestKey;
        private bool configured;
        public bool IsTutorial { get; private set; }
        private bool tutorialStartsSong, tutorialPassed;
        private int tutorialStep;
        private double tutorialAdvanceAt = -1;
        private UnityEngine.Video.VideoClip defaultBackground;
        private Coroutine pendingStart;
        private PlayState settingsReturnState = PlayState.Title;
        private InputAction touchInput;
        private readonly struct TouchContact
        {
            public readonly int TouchId, Pointer;
            public TouchContact(int touchId, int pointer) { TouchId = touchId; Pointer = pointer; }
        }
        private readonly Dictionary<TouchControl, TouchContact> heldTouches = new Dictionary<TouchControl, TouchContact>();
        private int nextTouchPointer = 1;
        private int? centerCharacterPointer;
        private float centerGrabX, centerGrabPosition;
        // x = reference grab X, y = initial lane position, z = lane width at grab height.
        private readonly Dictionary<int, Vector3> sideGestureGrabs = new Dictionary<int, Vector3>();
        public float CenterControlPosition { get; private set; } = 2;
        public bool IsCenterCharacterHeld => centerCharacterPointer.HasValue;
        public SongChart SelectedSong => song;
        public int SongCount => songLibrary.Length;
        public int SelectedSongIndex => Array.IndexOf(songLibrary, song);
        public bool HasChart => chart != null && chart.Length > 0;
        public bool IsTransitioning { get; private set; }
        public int SelectedBestScore => string.IsNullOrEmpty(bestKey) ? 0 : PlayerPrefs.GetInt(bestKey, 0);
        public float MusicVolume => musicVolume;
        public float HitSoundVolume => hitSoundVolume;
        public float InputOffsetMs => inputOffsetMs;
        public UnityEngine.Video.VideoClip MenuBackgroundClip => menus?.BackgroundClip;
        public SongChart SongAt(int index) => index >= 0 && index < songLibrary.Length ? songLibrary[index] : null;

        public PlayState State { get; private set; } = PlayState.Ready;
        public RhythmSession Session { get; private set; }
        public double SongTime => State == PlayState.Paused ? pausedTime : AudioSettings.dspTime - startDsp;

        private void Awake()
        {
            Application.targetFrameRate = 120;
            source = gameObject.AddComponent<AudioSource>();
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("Gonggam.MusicVolume", musicVolume));
            hitSoundVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("Gonggam.HitSoundVolume", hitSoundVolume));
            inputOffsetMs = TimingCalibration.ClampOffset(PlayerPrefs.GetFloat(InputOffsetPreferenceKey, inputOffsetMs));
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
            // Ignore unassigned library entries when constructing selection controls.
            songLibrary = Array.FindAll(songLibrary ?? Array.Empty<SongChart>(), item => item != null);
            if (song == null && songLibrary.Length > 0) song = songLibrary[0];
            var videos = new MenuVideoPlaylist(songLibrary, song != null ? song.backgroundVideo : defaultBackground, song);
            menus = new VideoFirstMenuView(this, view.Canvas, view.Content, videos);
            transition = new SceneTransitionView(view.Canvas, view.Content);
            ConfigureSong(false);
            if (configured)
            {
                State = PlayState.Title;
                backdrop.StopAndClear();
                menus.ShowTitle();
            }
            // Each finger reaches gameplay independently of transparent UI graphics and UI update order.
            // Observe the whole contact, including identity and phase. Separate press/position
            // actions can miss a new finger reusing a still-pressed slot at the same position.
            touchInput = new InputAction("Rhythm contacts", InputActionType.PassThrough, "<Touchscreen>/touch*");
            touchInput.performed += OnTouchChanged;
        }

        private void OnEnable()
        {
            menus?.Suspend(false);
            touchInput?.Enable();
        }

        private void OnDisable()
        {
            PauseSong();
            CancelTransition();
            if (State == PlayState.Loading)
            {
                State = PlayState.Ready;
                menus?.ShowSelection();
            }
            touchInput?.Disable();
            heldTouches.Clear();
            sideGestureGrabs.Clear();
            hitSounds?.Stop();
            menus?.Suspend(true);
        }

        private void OnTouchChanged(InputAction.CallbackContext context)
        {
            if (!(context.control is TouchControl touch)) return;
            TouchState state = context.ReadValue<TouchState>();
            bool tracked = heldTouches.TryGetValue(touch, out TouchContact contact);
            if (tracked && contact.TouchId != state.touchId)
            {
                // Slots are reusable; ownership belongs to a touch identity, not its array index.
                EndPointer(contact.Pointer);
                heldTouches.Remove(touch);
                tracked = false;
            }
            if (!state.isInProgress)
            {
                if (tracked)
                {
                    if (state.phase == UnityEngine.InputSystem.TouchPhase.Ended)
                        MovePointer(contact.Pointer, state.position);
                    EndPointer(contact.Pointer);
                }
                heldTouches.Remove(touch);
                return;
            }
            if (tracked)
            {
                if (state.phase != UnityEngine.InputSystem.TouchPhase.Began)
                    MovePointer(contact.Pointer, state.position);
                return;
            }
            if (state.phase != UnityEngine.InputSystem.TouchPhase.Began) return;
            if (State == PlayState.Title)
            {
                ContinueFromTitle(state.position);
                return;
            }
            int id = nextTouchPointer++;
            heldTouches.Add(touch, new TouchContact(state.touchId, id));
            BeginPointer(id, state.position);
        }

        private double InputTime => SongTime - (IsTutorial ? 0 : inputOffsetMs / 1000.0);
        public double JudgementTime => InputTime;
        public bool IsCenterInputHeld => IsCenterCharacterHeld || (Keyboard.current != null && Keyboard.current.spaceKey.isPressed &&
            (Session == null || !Session.PointerNeedsGrab(-102)));

        public void BeginPointer(int pointer, Vector2 screenPoint)
        {
            if (State != PlayState.Playing) return;
            if (!centerCharacterPointer.HasValue && view.CanGrabCenterCharacter(screenPoint))
            {
                view.TryReferencePoint(screenPoint, out Vector2 point);
                centerCharacterPointer = pointer;
                centerGrabX = point.x;
                centerGrabPosition = CenterControlPosition;
                view.PressPad(pointer, 2);
                Session?.Press(pointer, CenterControlPosition, InputTime);
                view.SetCenterControl(CenterControlPosition, true);
                return;
            }
            float lane = view.LanePositionAtScreenPoint(screenPoint);
            if (!float.IsNaN(lane)) view.PressPad(pointer, Mathf.Clamp(Mathf.FloorToInt(lane + .5f), 0, 4));
            if (IsCenterCharacterHeld && lane >= 1.5f && lane <= 2.5f) return;
            if (!float.IsNaN(lane) && (lane < 1.5f || lane > 2.5f) && view.TryReferencePoint(screenPoint, out Vector2 sidePoint))
                sideGestureGrabs[pointer] = new Vector3(sidePoint.x, lane,
                    PerspectiveLaneGeometry.LaneWidth(Mathf.Clamp(Mathf.FloorToInt(lane + .5f), 0, 4), sidePoint.y));
            Session?.Press(pointer, lane, InputTime);
        }

        public void MovePointer(int pointer, Vector2 screenPoint)
        {
            if (State != PlayState.Playing) return;
            if (centerCharacterPointer == pointer)
            {
                if (!view.TryReferencePoint(screenPoint, out Vector2 point)) return;
                // Relative horizontal displacement preserves the exact point where the body was grabbed.
                // Vertical thumb drift never moves the character off its floor or onto a side lane.
                CenterControlPosition = Mathf.Clamp(centerGrabPosition +
                    (point.x - centerGrabX) / PerspectiveLaneGeometry.LaneWidth(2, 885), 1.66f, 2.34f);
                Session?.SustainSpecial(pointer, CenterControlPosition, InputTime);
                view.SetCenterControl(CenterControlPosition, true);
                return;
            }
            float position = view.LanePositionAtScreenPoint(screenPoint);
            float gesturePosition = position;
            // Once captured, follow this finger beyond the starting lane and C
            // region. Re-hit-testing the road here used to drop diagonal swipes.
            if (sideGestureGrabs.TryGetValue(pointer, out Vector3 grab) &&
                view.TryReferencePoint(screenPoint, out Vector2 sidePoint))
                gesturePosition = grab.y + (sidePoint.x - grab.x) / grab.z;
            Session?.Move(pointer, position, InputTime, gesturePosition);
        }

        public void EndPointer(int pointer)
        {
            view.ReleasePad(pointer);
            sideGestureGrabs.Remove(pointer);
            if (State == PlayState.Playing) Session?.Release(pointer, InputTime);
            if (centerCharacterPointer == pointer) ResetCenterControl();
        }

        private void ResetCenterControl()
        {
            centerCharacterPointer = null;
            CenterControlPosition = CenterKeyboardPosition = 2;
            view?.SetCenterControl(2, false);
        }

        private void ConfigureSong(bool showMenu = true)
        {
            IsTutorial = false;
            tutorialAdvanceAt = -1;
            heldTouches.Clear();
            view.ShowLesson(false);
            sideGestureGrabs.Clear();
            ResetCenterControl();
            configured = false;
            source.Stop();
            hitSounds.Stop();
            backdrop.StopAndClear();
            Session = null;
            State = PlayState.Ready;
            try
            {
                if (song != null && song.music == null) throw new ArgumentException("Assign an AudioClip to the Song Chart.");
                approach = song != null ? Mathf.Max(0.5f, song.approachSeconds) : 1.8f;
                var notes = SpecialPatternExclusivity.Prepare(song != null ? song.notes : DemoSong.CreateChart());
                // Registered songs can play as music/video previews until their charts are authored.
                var validation = notes != null && notes.Count == 0 ? null : new RhythmSession(notes);
                chart = new ChartNote[validation != null ? validation.TotalNotes : 0];
                for (int i = 0; i < chart.Length; i++) chart[i] = validation.GetNote(i);
                trackTitle = song != null ? song.title : "NEON STEPS";
                string artist = song != null ? song.artist : "Original synth demo / 120 BPM";
                bestKey = "Gonggam.Best." + (song != null ? song.songId : "neon-steps-v9-two-thumbs") + SpecialPatternExclusivity.ScoreKeySuffix + RhythmSession.SpecialScoreKeySuffix;
                if (song == null && generatedClip == null) generatedClip = DemoSong.CreateAudio();
                source.clip = song != null ? song.music : generatedClip;
                backdrop.SetClip(song != null ? song.backgroundVideo : defaultBackground);
                duration = Mathf.Max(source.clip.length, validation != null ? validation.LastNoteTime + 1 : 0);
                view.CreateNotes(chart);
                configured = true;
                view.ShowReady(trackTitle, artist, PlayerPrefs.GetInt(bestKey, 0), duration);
                if (showMenu) menus.ShowSelection();
            }
            catch (ArgumentException exception)
            {
                view.ShowError(exception.Message);
                menus.ShowError(exception.Message);
                Debug.LogError(exception.Message, this);
            }
        }

        public void StartSong()
        {
            if (!configured || IsTransitioning || State == PlayState.Loading) return;
            if (IsTutorial) { BeginTutorialStep(); return; }
            if (State == PlayState.Ready && HasChart && PlayerPrefs.GetInt(FirstPlayLesson.SeenKey, 0) == 0)
            {
                BeginTutorial(true);
                return;
            }
            BeginTransition("플레이 준비", () =>
            {
                source.Stop();
                hitSounds.Stop();
                backdrop.Restart();
                State = PlayState.Loading;
                view.ShowLoading(trackTitle);
                menus.ShowLoading(trackTitle);
            }, () => backdrop.ReadyToStart, BeginPlayback, true);
        }

        public void ReplayTutorial()
        {
            if (configured && HasChart && State == PlayState.Ready && !IsTransitioning) BeginTutorial(false);
        }

        private void BeginTutorial(bool startSongAfter)
        {
            IsTutorial = true;
            tutorialStartsSong = startSongAfter;
            tutorialStep = 0;
            source.Stop();
            backdrop.StopAndClear();
            BeginTutorialStep();
        }

        private void BeginTutorialStep()
        {
            heldTouches.Clear();
            sideGestureGrabs.Clear();
            ResetCenterControl();
            hitSounds.Stop();
            tutorialAdvanceAt = -1;
            tutorialPassed = false;
            ChartNote[] lesson = FirstPlayLesson.Notes(tutorialStep);
            view.CreateNotes(lesson);
            Session = new RhythmSession(lesson);
            Session.Judged += OnJudged;
            startDsp = AudioSettings.dspTime;
            State = PlayState.Playing;
            menus.Hide();
            view.BeginRun(Session);
            UpdateTutorialCaption("빛나는 패드에서 연습하세요");
        }

        private void UpdateTutorialCaption(string status)
        {
            bool keyboard = !Application.isMobilePlatform && Keyboard.current != null;
            view.SetLesson(tutorialStep, FirstPlayLesson.Instruction(tutorialStep, keyboard), status);
        }

        private void TickTutorial(double time)
        {
            if (tutorialAdvanceAt < 0 && Session.Complete)
            {
                tutorialPassed = Session.Count(Judgement.Miss) == 0;
                tutorialAdvanceAt = time + 1.3;
                UpdateTutorialCaption(tutorialPassed ? (tutorialStep == 3 ? "좋아요! 연습을 마쳤어요" : "성공! 다음 동작으로 넘어가요") :
                    "괜찮아요. 같은 동작을 다시 연습해요");
            }
            if (tutorialAdvanceAt < 0 || time < tutorialAdvanceAt) return;
            if (tutorialPassed) tutorialStep++;
            if (tutorialStep == FirstPlayLesson.Count) FinishTutorial(true);
            else BeginTutorialStep();
        }

        public void SkipTutorial()
        {
            if (IsTutorial && State == PlayState.Playing) FinishTutorial(false);
        }

        private void FinishTutorial(bool completed)
        {
            bool startSongAfter = tutorialStartsSong;
            PlayerPrefs.SetInt(FirstPlayLesson.SeenKey, 1);
            if (completed) PlayerPrefs.SetInt(FirstPlayLesson.CompletedKey, 1);
            PlayerPrefs.Save();
            // Restore the selected chart before any scheduled music or score-saving path.
            ConfigureSong(false);
            if (startSongAfter) StartSong();
            else menus.ShowSelection();
        }

        private void BeginTransition(string title, Action prepare, Func<bool> ready = null, Action completed = null, bool canCancel = false)
        {
            if (IsTransitioning) return;
            // Zero duration keeps menu navigation immediate, useful for timing-focused play tests.
            if (sceneTransitionSeconds <= 0 && !canCancel) { prepare(); completed?.Invoke(); return; }
            IsTransitioning = true;
            transition.Show(title, canCancel ? ReturnToSelection : (UnityEngine.Events.UnityAction)null);
            prepare();
            menus.SetPageVisible(false);
            transition.Tick();
            if (sceneTransitionSeconds <= 0 && (ready == null || ready()))
            {
                IsTransitioning = false;
                transition.Hide();
                menus.SetPageVisible(true);
                completed?.Invoke();
                return;
            }
            pendingStart = StartCoroutine(WaitForTransition(ready, completed));
        }

        private IEnumerator WaitForTransition(Func<bool> ready, Action completed)
        {
            double began = Time.realtimeSinceStartupAsDouble;
            double minimum = Math.Max(0, sceneTransitionSeconds);
            do
            {
                yield return null;
            } while ((Time.realtimeSinceStartupAsDouble - began < minimum || (ready != null && !ready()))
                && Time.realtimeSinceStartupAsDouble - began < 15);
            pendingStart = null;
            IsTransitioning = false;
            transition.Hide();
            menus.SetPageVisible(true);
            if (ready != null && !ready())
            {
                State = PlayState.Ready;
                view.ShowError("Video preparation timed out. Select the song again to retry.");
                menus.ShowError("영상 준비 시간이 초과되었습니다. 곡을 다시 선택해 주세요.");
                yield break;
            }
            completed?.Invoke();
        }

        private void CancelTransition()
        {
            if (pendingStart != null) StopCoroutine(pendingStart);
            pendingStart = null;
            IsTransitioning = false;
            transition?.Hide();
            menus?.SetPageVisible(true);
            menus?.CancelTitleExit();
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
            menus.Hide();
            ResetCenterControl();
            view.BeginRun(Session);
            backdrop.Restart();
        }

        private void OnJudged(HitResult result)
        {
            view.ShowJudgement(result, Session);
            if (State == PlayState.Playing)
                hitSounds.PlayJudgement(Session, result, song != null ? song.bpm : 120f, hitSoundVolume);
        }

        public void ChangeSong(int direction)
        {
            if (IsTransitioning || songLibrary.Length < 2 || State != PlayState.Ready) return;
            int index = (SelectedSongIndex + (direction < 0 ? -1 : 1) + songLibrary.Length) % songLibrary.Length;
            song = songLibrary[index];
            ConfigureSong();
        }

        public void SelectSong(int index)
        {
            if (IsTransitioning || State != PlayState.Ready || index < 0 || index >= songLibrary.Length || song == songLibrary[index]) return;
            song = songLibrary[index];
            ConfigureSong();
        }

        public void ReturnToTitle()
        {
            BeginTransition("타이틀로 이동", () =>
            {
                source.Stop();
                hitSounds.Stop();
                backdrop.StopAndClear();
                State = PlayState.Title;
                menus.ShowTitle();
            }, () => menus.BackgroundReady);
        }

        public void ContinueFromTitle(Vector2 screenPoint)
        {
            if (!isActiveAndEnabled || State != PlayState.Title || IsTransitioning) return;
            IsTransitioning = true;
            menus.PlayTitleExit(screenPoint);
            pendingStart = StartCoroutine(WaitForTitleExit());
        }

        private IEnumerator WaitForTitleExit()
        {
            // The menu's unscaled clock pauses on focus loss, so the response is never skipped.
            while (!menus.TitleExitComplete) yield return null;
            pendingStart = null;
            IsTransitioning = false;
            ReturnToSelection();
        }

        public void ShowSettings()
        {
            if ((State != PlayState.Title && State != PlayState.Ready) || IsTransitioning) return;
            settingsReturnState = State;
            BeginTransition("설정", () => { State = PlayState.Settings; menus.ShowSettings(); }, () => menus.BackgroundReady);
        }

        public void CloseSettings()
        {
            if (State != PlayState.Settings || IsTransitioning) return;
            if (settingsReturnState == PlayState.Ready) ReturnToSelection();
            else ReturnToTitle();
        }

        public void SetMusicVolume(float value)
        {
            musicVolume = Mathf.Clamp01(value);
            source.volume = musicVolume;
            menus?.SetMusicVolume(musicVolume);
            PlayerPrefs.SetFloat("Gonggam.MusicVolume", musicVolume);
        }

        public void SetHitSoundVolume(float value)
        {
            hitSoundVolume = Mathf.Clamp01(value);
            if (hitSoundVolume == 0) hitSounds.Stop();
            PlayerPrefs.SetFloat("Gonggam.HitSoundVolume", hitSoundVolume);
        }

        public void SetInputOffsetMs(float value)
        {
            // Changing the clock under an active hold would invalidate its samples.
            if (State == PlayState.Playing || State == PlayState.Paused || State == PlayState.Loading) return;
            inputOffsetMs = TimingCalibration.ClampOffset(value);
            PlayerPrefs.SetFloat(InputOffsetPreferenceKey, inputOffsetMs);
            PlayerPrefs.Save();
        }

        public void ReturnToSelection()
        {
            if (IsTransitioning && State != PlayState.Loading) return;
            CancelTransition();
            BeginTransition("노래 선택", () => ConfigureSong(), () => !configured || menus.BackgroundReady);
        }

        public float CenterKeyboardPosition { get; private set; } = 2f;

        public void PressLane(int lane)
        {
            if (lane == 2 && IsCenterCharacterHeld) return;
            if (State == PlayState.Playing && lane >= 0 && lane < 5)
            {
                view.PressPad(-100 - lane, lane);
                Session?.Press(-100 - lane, lane == 2 ? CenterKeyboardPosition : lane, InputTime);
            }
        }

        private void Update()
        {
            RefreshLayout();
            menus?.Tick();
            transition?.Tick();
            if (!configured) return;
            Keyboard keyboard = Keyboard.current;
            if (IsTransitioning)
            {
                if (State == PlayState.Loading && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) ReturnToSelection();
                return;
            }
            if (State == PlayState.Title)
            {
                Mouse mouse = Mouse.current;
                if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                    ContinueFromTitle(mouse.position.ReadValue());
                else if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
                    ContinueFromTitle(new Vector2(Screen.width * .5f, Screen.height * .35f));
                return;
            }
            if (keyboard != null && State == PlayState.Ready)
            {
                if (keyboard.leftArrowKey.wasPressedThisFrame) ChangeSong(-1);
                if (keyboard.rightArrowKey.wasPressedThisFrame) ChangeSong(1);
            }
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                if (State == PlayState.Ready) ReturnToTitle();
                else if (State == PlayState.Settings) CloseSettings();
                else if (State == PlayState.Loading || State == PlayState.Results) ReturnToSelection();
                else TogglePause();
            }
            if (keyboard != null && keyboard.enterKey.wasPressedThisFrame)
            {
                if (State == PlayState.Settings) CloseSettings();
                else if (State == PlayState.Paused) ResumeSong();
                else if (State == PlayState.Ready || State == PlayState.Results) StartSong();
            }
            if (State == PlayState.Playing)
            {
                if (keyboard != null)
                    for (int lane = 0; lane < 5; lane++)
                        if (!keyboard[keys[lane]].isPressed) view.ReleasePad(-100 - lane);
                if (keyboard != null && !IsCenterCharacterHeld && (keyboard.spaceKey.isPressed ||
                    !(keyboard.dKey.isPressed || keyboard.fKey.isPressed || keyboard.jKey.isPressed || keyboard.kKey.isPressed)))
                {
                    float direction = (keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed ? 1 : 0);
                    CenterKeyboardPosition = Mathf.Clamp(CenterKeyboardPosition + direction * Time.unscaledDeltaTime * 1.8f, 1.66f, 2.34f);
                }
                if (keyboard != null)
                    for (int lane = 0; lane < 5; lane++)
                        if (keyboard[keys[lane]].wasPressedThisFrame) PressLane(lane);
                if (keyboard != null && Session != null)
                {
                    int flick = (keyboard.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (keyboard.leftArrowKey.wasPressedThisFrame ? 1 : 0);
                    for (int lane = 0; lane < 5; lane++)
                    {
                        if (lane == 2) continue;
                        int pointer = -100 - lane;
                        if (!keyboard[keys[lane]].isPressed &&
                            float.IsNaN(Session.PointerTarget(pointer, InputTime)))
                            Session.Release(pointer, InputTime);
                        else if (keyboard[keys[lane]].isPressed && flick != 0) Session.Flick(pointer, flick, InputTime);
                    }
                }
                double time = SongTime;
                foreach (var contact in heldTouches)
                    if (contact.Key.press.isPressed) MovePointer(contact.Value.Pointer, contact.Key.position.ReadValue());
                if (centerCharacterPointer.HasValue)
                    Session?.SustainSpecial(centerCharacterPointer.Value, CenterControlPosition, InputTime);
                else
                {
                    CenterControlPosition = CenterKeyboardPosition;
                    if (keyboard != null && keyboard.spaceKey.isPressed)
                        Session?.SustainSpecial(-102, CenterKeyboardPosition, InputTime);
                    else if (Session != null && Session.PointerIsSpecial(-102))
                        Session.Release(-102, InputTime);
                }
                // Desktop equivalent: keep the key beneath the moving path held, handing
                // over to the neighbouring key as the ribbon crosses a lane boundary.
                if (Session != null)
                    for (int lane = 0; lane < 5; lane++)
                    {
                        int pointer = -100 - lane;
                        float target = Session.PointerTarget(pointer, InputTime);
                        if (float.IsNaN(target)) continue;
                        int key = Mathf.Clamp(Mathf.RoundToInt(target), 0, 4);
                        float position = Session.PointerIsSpecial(pointer) ? CenterKeyboardPosition : target;
                        Session.Move(pointer, keyboard != null && keyboard[keys[key]].isPressed ? position : float.NaN, InputTime);
                    }
                Session?.Advance(time - (IsTutorial ? 0 : inputOffsetMs / 1000.0));
                hitSounds.UpdateSpecial(Session, InputTime, hitSoundVolume, Time.unscaledDeltaTime);
                RenderNotes(time);
                if (IsTutorial) TickTutorial(time);
                else
                {
                    backdrop.Synchronize(time, true);
                    if (time >= duration && (Session == null || Session.Complete)) FinishSong();
                }
            }
            else if (State == PlayState.Paused)
            {
                RenderNotes(pausedTime);
                if (!IsTutorial) backdrop.Synchronize(pausedTime, false);
            }
            view.Tick(State == PlayState.Playing);
        }

        private void RefreshLayout()
        {
            view?.RefreshLayout();
            menus?.RefreshLayout();
            transition?.RefreshLayout();
        }
        private void RenderNotes(double time) => view.RenderNotes(Session, time - (IsTutorial ? 0 : inputOffsetMs / 1000.0),
            IsTutorial ? FirstPlayLesson.Approach : approach);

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
            sideGestureGrabs.Clear();
            CenterKeyboardPosition = CenterControlPosition;
            centerCharacterPointer = null; // Focus loss and pause require a fresh character grab.
            hitSounds.Stop();
            if (pausedTime < 0) source.Stop();
            else source.Pause();
            State = PlayState.Paused;
            backdrop.Pause();
            view.ShowPause(trackTitle);
            view.HideMenu();
            menus.ShowPause(trackTitle);
        }

        public void ResumeSong()
        {
            if (State != PlayState.Paused) return;
            // Restart only the current practice step after focus loss or a pause.
            if (IsTutorial) { BeginTutorialStep(); return; }
            startDsp = AudioSettings.dspTime - pausedTime;
            if (pausedTime < 0) source.PlayScheduled(startDsp);
            else source.UnPause();
            State = PlayState.Playing;
            Session?.ResumeHolds(InputTime);
            backdrop.Resume(pausedTime);
            menus.Hide();
            view.HideMenu();
        }

        private void FinishSong()
        {
            ResetCenterControl();
            State = PlayState.Results;
            source.Stop();
            hitSounds.Stop();
            backdrop.StopAndClear();
            if (Session == null)
            {
                BeginTransition("플레이 결과", () => { view.ShowPreviewComplete(trackTitle); menus.ShowResults(null, 0); }, () => menus.BackgroundReady);
                return;
            }
            int previousBest = PlayerPrefs.GetInt(bestKey, 0);
            bool newRecord = Session.Score > previousBest;
            int best = Mathf.Max(Session.Score, previousBest);
            PlayerPrefs.SetInt(bestKey, best);
            PlayerPrefs.Save();
            BeginTransition("플레이 결과", () => { view.ShowResults(Session, best); menus.ShowResults(Session, best, newRecord); }, () => menus.BackgroundReady);
        }

        private void OnApplicationPause(bool paused) { if (paused) PauseSong(); menus?.Suspend(paused); }
        private void OnApplicationFocus(bool focused) { if (!focused) PauseSong(); menus?.Suspend(!focused); }
        private void OnDestroy()
        {
            touchInput?.Dispose();
            hitSounds?.Dispose();
            menus?.Dispose();
            transition?.Dispose();
            view?.Dispose();
            if (generatedClip != null) Destroy(generatedClip);
        }
    }
}
