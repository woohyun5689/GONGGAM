using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Gonggam.Rhythm
{
    public enum PlayState { Ready, Playing, Paused, Results, Loading, Title, Settings, Calibration }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(VideoBackdrop))]
    public sealed class RhythmGameController : MonoBehaviour
    {
        public const string InputOffsetPreferenceKey = "Gonggam.InputOffsetMs";
        public const string AudioOffsetPreferenceKey = "Gonggam.AudioOffsetMs";
        private const string AudioMixRevisionKey = "Gonggam.AudioMixRevision";
        private const float DefaultMusicVolume = 0.70f;
        private const float DefaultHitSoundVolume = 0.90f;
        public const float MinNoteSpeed = 0.5f, MaxNoteSpeed = 3f;
        private float noteSpeed = 1f, backgroundBrightness = 1f, laneOpacity = .48f;
        private bool backgroundVideoEnabled = true, simpleHitEffects;
        [SerializeField] private SongChart song;
        [SerializeField] private SongChart[] songLibrary = Array.Empty<SongChart>();
        [SerializeField, Range(0, 1)] private float musicVolume = DefaultMusicVolume;
        [Tooltip("Volume of successful note hits. Set to 0 to mute hit sounds.")]
        [SerializeField, Range(0, 1)] private float hitSoundVolume = DefaultHitSoundVolume;
        [Tooltip("Positive values compensate for late input, in milliseconds.")]
        [SerializeField, Range(-TimingCalibration.MaxOffsetMs, TimingCalibration.MaxOffsetMs)] private float inputOffsetMs;
        [Tooltip("Positive values play music earlier to compensate for output latency, in milliseconds.")]
        [SerializeField, Range(-TimingCalibration.MaxOffsetMs, TimingCalibration.MaxOffsetMs)] private float audioOffsetMs;
        [Tooltip("Minimum time for loading between screens. Zero disables decorative menu transitions.")]
        [SerializeField, Range(0, 2)] private float sceneTransitionSeconds = 0.45f;
        private readonly Key[] keys = { Key.D, Key.F, Key.Space, Key.J, Key.K };
        private ReferencePlayfieldView view;
        private VideoFirstMenuView menus;
        private SceneTransitionView transition;
        private TouchFeedbackGraphic touchFeedback;
        private VideoBackdrop backdrop;
        private AudioSource source;
        private HitSoundPlayer hitSounds;
        private AudioClip generatedClip;
        private ChartNote[] chart;
        private double startDsp, pausedTime;
        private float approach, duration;
        private string trackTitle, bestKey;
        private bool configured;
        private bool showingError;
        private bool applicationPaused, applicationFocused = true, applicationSuspended;
        private double suspensionStarted, suspendedDuration;
        public bool IsTutorial { get; private set; }
        private bool tutorialStartsSong, tutorialPassed;
        private int tutorialStep;
        private double tutorialAdvanceAt = -1;
        private UnityEngine.Video.VideoClip defaultBackground;
        private Coroutine pendingStart;
        private PlayState settingsReturnState = PlayState.Title;
        private InputAction touchInput;
        private sealed class TouchContact
        {
            public readonly int TouchId, Pointer;
            public Vector2 Position;
            public double EventTime, SampleTime;
            public TouchContact(int touchId, int pointer, Vector2 position, double eventTime, double sampleTime)
            {
                TouchId = touchId; Pointer = pointer; Position = position;
                EventTime = eventTime; SampleTime = sampleTime;
            }
        }
        private readonly Dictionary<TouchControl, TouchContact> heldTouches = new Dictionary<TouchControl, TouchContact>();
        private double inputClockTime, inputClockSongTime, inputEpoch;
        private InputDevice touchEventDevice;
        private double touchEventTime;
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
        public bool CanPlaySelectedSong => configured;
        public bool IsTransitioning { get; private set; }
        public int SelectedBestScore => string.IsNullOrEmpty(bestKey) ? 0 : PlayerPrefs.GetInt(bestKey, 0);
        public float MusicVolume => musicVolume;
        public float HitSoundVolume => hitSoundVolume;
        public float InputOffsetMs => inputOffsetMs;
        public float AudioOffsetMs => audioOffsetMs;
        public float NoteSpeed => noteSpeed;
        public float BackgroundBrightness => backgroundBrightness;
        public float LaneOpacity => laneOpacity;
        public bool BackgroundVideoEnabled => backgroundVideoEnabled;
        public bool SimpleHitEffects => simpleHitEffects;
        private float DisplayApproach => Mathf.Max(.5f, approach / noteSpeed);
        private double MusicStartDsp => startDsp - audioOffsetMs / 1000.0;
        private double MusicEndTime => source.clip == null ? duration : Math.Max(duration, source.clip.length - audioOffsetMs / 1000.0);
        private bool MusicHasStarted(double songTime) => songTime + audioOffsetMs / 1000.0 >= 0;
        public UnityEngine.Video.VideoClip MenuBackgroundClip => menus?.BackgroundClip;
        public SongChart SongAt(int index) => index >= 0 && index < songLibrary.Length ? songLibrary[index] : null;

        public PlayState State { get; private set; } = PlayState.Ready;
        private bool CanShowTouchFeedback => !applicationSuspended && State != PlayState.Title && State != PlayState.Playing;
        public RhythmSession Session { get; private set; }
        public double SongTime => State == PlayState.Paused ? pausedTime : AudioSettings.dspTime - startDsp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void DisablePlayerRenderingDebugger()
        {
#if !UNITY_EDITOR
            // URP's development-player touch shortcut conflicts with rhythm-game multitouch.
            // Disable its updater before AfterSceneLoad registers the debug input gestures.
            var debug = UnityEngine.Rendering.DebugManager.instance;
            debug.enableRuntimeUI = false;
            debug.displayRuntimeUI = false;
            debug.displayPersistentRuntimeUI = false;
#endif
        }

        private void Awake()
        {
            Application.targetFrameRate = 120;
            source = gameObject.AddComponent<AudioSource>();
            LoadAudioVolumes();
            LoadPlaySettings();
            inputOffsetMs = TimingCalibration.ClampOffset(PlayerPrefs.GetFloat(InputOffsetPreferenceKey, inputOffsetMs));
            audioOffsetMs = TimingCalibration.ClampOffset(PlayerPrefs.GetFloat(AudioOffsetPreferenceKey, audioOffsetMs));
            source.playOnAwake = false;
            source.volume = musicVolume;
            source.spatialBlend = 0;
            source.ignoreListenerPause = true;
            hitSounds = new HitSoundPlayer(transform);
            view = new ReferencePlayfieldView(this, transform);
            backdrop = GetComponent<VideoBackdrop>();
            if (backdrop == null) backdrop = gameObject.AddComponent<VideoBackdrop>();
            backdrop.SetPresentation(backgroundVideoEnabled, backgroundBrightness);
            backdrop.Initialize(view.Canvas.transform);
            defaultBackground = backdrop.Clip;
            // Ignore unassigned library entries when constructing selection controls.
            songLibrary = Array.FindAll(songLibrary ?? Array.Empty<SongChart>(), item => item != null);
            if (song == null && songLibrary.Length > 0) song = songLibrary[0];
            var videos = new MenuVideoPlaylist(songLibrary, song != null ? song.backgroundVideo : defaultBackground, song);
            menus = new VideoFirstMenuView(this, view.Canvas, view.Content, videos);
            transition = new SceneTransitionView(view.Canvas, view.Content);
            touchFeedback = TouchFeedbackGraphic.Create(view.Canvas);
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
            InputSystem.onBeforeUpdate += CaptureInputClock;
            InputSystem.onEvent += ObserveTouchEvent;
            InputSystem.onAfterUpdate += FinishInputUpdate;
            InputSystem.onDeviceChange += OnTouchDeviceChange;
        }

        private void OnEnable()
        {
            UpdateApplicationSuspension();
            touchInput?.Enable();
        }

        private void OnDisable()
        {
            UpdateApplicationSuspension();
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
            PlayerPrefs.Save();
        }

        private void CaptureInputClock()
        {
            // Input events use the realtime clock, not the audio DSP clock. Take one
            // correspondence per input update so buffered contacts retain their spacing.
            inputClockTime = InputState.currentTime;
            inputClockSongTime = InputTime;
        }

        private void BeginInputEpoch()
        {
            // Starting, restarting or resuming play must also remove unfinished menu bursts.
            touchFeedback?.ClearTouches();
            heldTouches.Clear();
            sideGestureGrabs.Clear();
            inputEpoch = InputState.currentTime;
            CaptureInputClock();
        }

        private void ObserveTouchEvent(InputEventPtr inputEvent, InputDevice device)
        {
            touchEventDevice = device is Touchscreen &&
                (inputEvent.IsA<StateEvent>() || inputEvent.IsA<DeltaStateEvent>()) ? device : null;
            touchEventTime = inputEvent.time;
        }

        private void FinishInputUpdate() => touchEventDevice = null;

        private void OnTouchDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!(device is Touchscreen) || (change != InputDeviceChange.Removed &&
                change != InputDeviceChange.Disconnected && change != InputDeviceChange.Disabled &&
                change != InputDeviceChange.SoftReset && change != InputDeviceChange.HardReset)) return;
            var removed = new List<TouchControl>();
            foreach (var entry in heldTouches)
            {
                if (entry.Key.device != device) continue;
                EndPointer(entry.Value.Pointer);
                removed.Add(entry.Key);
            }
            foreach (TouchControl touch in removed) heldTouches.Remove(touch);
        }

        private void OnTouchChanged(InputAction.CallbackContext context)
        {
            if (!(context.control is TouchControl touch)) return;
            // Touchscreen resets delta/tap metadata with synthetic current-time changes
            // before onBeforeUpdate. Those are not physical samples and must not age
            // the contact ahead of the buffered move/release about to be delivered.
            if (touchEventDevice != touch.device || Math.Abs(context.time - touchEventTime) > .000001) return;
            TouchState state = context.ReadValue<TouchState>();
            if (CanShowTouchFeedback && state.phase == UnityEngine.InputSystem.TouchPhase.Began)
                touchFeedback?.ShowTouch(state.position);
            if (State == PlayState.Title && state.phase == UnityEngine.InputSystem.TouchPhase.Began)
            {
                ContinueFromTitle(state.position);
                return;
            }
            // A buffered press from before a restart/resume must not grab the new run.
            if (State != PlayState.Playing || context.time < inputEpoch) return;
            double sampleTime = inputClockSongTime + Math.Min(0, context.time - inputClockTime);
            bool tracked = heldTouches.TryGetValue(touch, out TouchContact contact);
            if (tracked)
            {
                if (context.time < contact.EventTime) return;
                // Stationary frame samples may already have advanced this contact.
                // Never rewind a hold/flick when a delayed device sample arrives.
                sampleTime = Math.Max(sampleTime, contact.SampleTime);
                contact.EventTime = context.time;
                contact.SampleTime = sampleTime;
                contact.Position = state.position;
            }
            if (tracked && contact.TouchId != state.touchId)
            {
                // Slots are reusable; ownership belongs to a touch identity, not its array index.
                EndPointerAtTime(contact.Pointer, sampleTime);
                heldTouches.Remove(touch);
                tracked = false;
                // The replacement finger has its own history, even when its slot's
                // previous contact already received a stationary frame sample.
                sampleTime = inputClockSongTime + Math.Min(0, context.time - inputClockTime);
            }
            if (!state.isInProgress)
            {
                if (tracked)
                {
                    if (state.phase == UnityEngine.InputSystem.TouchPhase.Ended)
                        MovePointerAtTime(contact.Pointer, state.position, sampleTime);
                    EndPointerAtTime(contact.Pointer, sampleTime);
                }
                heldTouches.Remove(touch);
                return;
            }
            if (tracked)
            {
                if (state.phase != UnityEngine.InputSystem.TouchPhase.Began)
                    MovePointerAtTime(contact.Pointer, state.position, sampleTime);
                return;
            }
            if (state.phase != UnityEngine.InputSystem.TouchPhase.Began) return;
            int id = nextTouchPointer++;
            heldTouches.Add(touch, new TouchContact(state.touchId, id, state.position, context.time, sampleTime));
            BeginPointerAtTime(id, state.position, sampleTime);
        }

        private double InputTime => SongTime - (IsTutorial ? 0 : inputOffsetMs / 1000.0);
        public double JudgementTime => InputTime;
        public bool IsCenterInputHeld => IsCenterCharacterHeld || (Keyboard.current != null && Keyboard.current.spaceKey.isPressed &&
            (Session == null || !Session.PointerNeedsGrab(-102)));

        public void BeginPointer(int pointer, Vector2 screenPoint) => BeginPointerAtTime(pointer, screenPoint, InputTime);

        private void BeginPointerAtTime(int pointer, Vector2 screenPoint, double sampleTime)
        {
            if (State != PlayState.Playing) return;
            if (!centerCharacterPointer.HasValue && view.CanGrabCenterCharacter(screenPoint))
            {
                view.TryReferencePoint(screenPoint, out Vector2 point);
                centerCharacterPointer = pointer;
                centerGrabX = point.x;
                centerGrabPosition = CenterControlPosition;
                view.PressPad(pointer, 2);
                Session?.Press(pointer, CenterControlPosition, sampleTime);
                view.SetCenterControl(CenterControlPosition, true);
                return;
            }
            float lane = view.LanePositionAtScreenPoint(screenPoint);
            if (!float.IsNaN(lane)) view.PressPad(pointer, Mathf.Clamp(Mathf.FloorToInt(lane + .5f), 0, 4));
            if (IsCenterCharacterHeld && lane >= 1.5f && lane <= 2.5f) return;
            if (!float.IsNaN(lane) && (lane < 1.5f || lane > 2.5f) && view.TryReferencePoint(screenPoint, out Vector2 sidePoint))
                sideGestureGrabs[pointer] = new Vector3(sidePoint.x, lane,
                    PerspectiveLaneGeometry.LaneWidth(Mathf.Clamp(Mathf.FloorToInt(lane + .5f), 0, 4), sidePoint.y));
            Session?.Press(pointer, lane, sampleTime);
        }

        public void MovePointer(int pointer, Vector2 screenPoint) => MovePointerAtTime(pointer, screenPoint, InputTime);

        private void MovePointerAtTime(int pointer, Vector2 screenPoint, double sampleTime)
        {
            if (State != PlayState.Playing) return;
            if (centerCharacterPointer == pointer)
            {
                if (!view.TryReferencePoint(screenPoint, out Vector2 point)) return;
                // Relative horizontal displacement preserves the exact point where the body was grabbed.
                // Vertical thumb drift never moves the character off its floor or onto a side lane.
                CenterControlPosition = Mathf.Clamp(centerGrabPosition +
                    (point.x - centerGrabX) / PerspectiveLaneGeometry.LaneWidth(2, 885), 1.66f, 2.34f);
                Session?.SustainSpecial(pointer, CenterControlPosition, sampleTime);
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
            Session?.Move(pointer, position, sampleTime, gesturePosition);
        }

        public void EndPointer(int pointer) => EndPointerAtTime(pointer, InputTime);

        private void EndPointerAtTime(int pointer, double sampleTime)
        {
            view.ReleasePad(pointer);
            sideGestureGrabs.Remove(pointer);
            if (State == PlayState.Playing) Session?.Release(pointer, sampleTime);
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
            showingError = false;
            chart = Array.Empty<ChartNote>();
            bestKey = null;
            duration = 0;
            source.Stop();
            source.clip = null;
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
                showingError = true;
                view.ShowError(exception.Message);
                menus.ShowError(exception.Message);
                Debug.LogError(exception.Message, this);
            }
        }

        public void StartSong()
        {
            if (!configured || showingError || applicationSuspended || !isActiveAndEnabled ||
                IsTransitioning || State == PlayState.Loading) return;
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
            bool fromMenu = State == PlayState.Settings && settingsReturnState == PlayState.Ready;
            if (configured && HasChart && (State == PlayState.Ready || fromMenu) && !IsTransitioning)
            {
                PlayerPrefs.Save();
                menus.CloseMenu();
                BeginTutorial(false);
            }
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
            BeginInputEpoch();
            menus.Hide();
            view.BeginRun(Session);
            UpdateTutorialCaption("빛나는 패드에서 연습하세요");
        }

        private void UpdateTutorialCaption(string status)
        {
            view.SetLesson(tutorialStep, FirstPlayLesson.Instruction(tutorialStep, false), status);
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
            else if (configured) menus.ShowSelection();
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
            double began = ForegroundTime;
            double minimum = Math.Max(0, sceneTransitionSeconds);
            do
            {
                yield return null;
            } while (applicationSuspended || ((ForegroundTime - began < minimum || (ready != null && !ready()))
                && ForegroundTime - began < 15));
            pendingStart = null;
            IsTransitioning = false;
            transition.Hide();
            menus.SetPageVisible(true);
            if (ready != null && !ready())
            {
                State = PlayState.Ready;
                showingError = true;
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
            startDsp = AudioSettings.dspTime + Math.Max(3, DisplayApproach);
            source.timeSamples = 0;
            source.PlayScheduled(MusicStartDsp);
            State = PlayState.Playing;
            BeginInputEpoch();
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
            menus?.SetSelectionDirection(direction);
            int index = (SelectedSongIndex + (direction < 0 ? -1 : 1) + songLibrary.Length) % songLibrary.Length;
            song = songLibrary[index];
            ConfigureSong();
        }

        public void SelectSong(int index)
        {
            if (IsTransitioning || State != PlayState.Ready || index < 0 || index >= songLibrary.Length ||
                (configured && song == songLibrary[index])) return;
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
                showingError = false;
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

        public void ShowMenu()
        {
            if (State != PlayState.Ready || IsTransitioning) return;
            settingsReturnState = State;
            State = PlayState.Settings;
            menus.ShowMenu();
        }

        public void ShowSettings()
        {
            if ((State != PlayState.Title && State != PlayState.Ready) || IsTransitioning) return;
            settingsReturnState = State;
            State = PlayState.Settings;
            menus.ShowSettings();
        }

        public void CloseSettings()
        {
            if (State != PlayState.Settings || IsTransitioning) return;
            PlayerPrefs.Save();
            if (menus.BackToMenu()) return;
            menus.CloseMenu();
            State = settingsReturnState;
            if (State == PlayState.Ready) menus.ShowSelection();
            else menus.ShowTitle();
        }

        public void ShowTimingCalibration()
        {
            if (State != PlayState.Settings || IsTransitioning) return;
            PlayerPrefs.Save();
            BeginTransition("판정 보정", () => { State = PlayState.Calibration; menus.ShowTimingCalibration(); });
        }

        public void CloseTimingCalibration()
        {
            if (State != PlayState.Calibration || IsTransitioning) return;
            PlayerPrefs.Save();
            BeginTransition("설정으로", () => { State = PlayState.Settings; menus.ShowSettings(true); }, () => menus.BackgroundReady);
        }

        private static float FiniteSetting(float value, float fallback, float min, float max) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);

        private void LoadPlaySettings()
        {
            noteSpeed = Mathf.Round(FiniteSetting(PlayerPrefs.GetFloat("Gonggam.NoteSpeed", 1), 1,
                MinNoteSpeed, MaxNoteSpeed) * 10) / 10;
            backgroundBrightness = FiniteSetting(PlayerPrefs.GetFloat("Gonggam.BackgroundBrightness", 1), 1, 0, 1);
            laneOpacity = FiniteSetting(PlayerPrefs.GetFloat("Gonggam.LaneOpacity", .48f), .48f, 0, 1);
            backgroundVideoEnabled = PlayerPrefs.GetInt("Gonggam.BackgroundVideoEnabled", 1) != 0;
            simpleHitEffects = PlayerPrefs.GetInt("Gonggam.SimpleHitEffects", 0) != 0;
        }

        public void SetNoteSpeed(float value)
        {
            noteSpeed = Mathf.Round(FiniteSetting(value, 1, MinNoteSpeed, MaxNoteSpeed) * 10) / 10;
            PlayerPrefs.SetFloat("Gonggam.NoteSpeed", noteSpeed);
        }

        public void SetBackgroundBrightness(float value)
        {
            backgroundBrightness = FiniteSetting(value, 1, 0, 1);
            PlayerPrefs.SetFloat("Gonggam.BackgroundBrightness", backgroundBrightness);
            ApplyBackgroundSettings();
        }

        public void SetLaneOpacity(float value)
        {
            laneOpacity = FiniteSetting(value, .48f, 0, 1);
            PlayerPrefs.SetFloat("Gonggam.LaneOpacity", laneOpacity);
            view?.ApplyPlaySettings();
        }

        public void SetBackgroundVideoEnabled(bool value)
        {
            backgroundVideoEnabled = value;
            PlayerPrefs.SetInt("Gonggam.BackgroundVideoEnabled", value ? 1 : 0);
            ApplyBackgroundSettings();
        }

        private void ApplyBackgroundSettings()
        {
            backdrop?.SetPresentation(backgroundVideoEnabled, backgroundBrightness);
            menus?.ApplyBackgroundSettings();
        }

        public void SetSimpleHitEffects(bool value)
        {
            simpleHitEffects = value;
            PlayerPrefs.SetInt("Gonggam.SimpleHitEffects", value ? 1 : 0);
            view?.ApplyPlaySettings();
        }

        private void LoadAudioVolumes()
        {
            const string musicKey = "Gonggam.MusicVolume";
            const string hitsKey = "Gonggam.HitSoundVolume";
            int mixRevision = PlayerPrefs.GetInt(AudioMixRevisionKey, 0);
            if (mixRevision < 2)
            {
                // Restore revision 1's music default, retaining other levels and mute.
                if (mixRevision == 1 && PlayerPrefs.HasKey(musicKey) && Mathf.Approximately(PlayerPrefs.GetFloat(musicKey), 0.45f))
                    PlayerPrefs.SetFloat(musicKey, DefaultMusicVolume);
                if (mixRevision < 1 && PlayerPrefs.HasKey(hitsKey) && Mathf.Approximately(PlayerPrefs.GetFloat(hitsKey), 0.65f))
                    PlayerPrefs.SetFloat(hitsKey, DefaultHitSoundVolume);
                PlayerPrefs.SetInt(AudioMixRevisionKey, 2);
                PlayerPrefs.Save();
            }
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(musicKey, musicVolume));
            hitSoundVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(hitsKey, hitSoundVolume));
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

        public void SetAudioOffsetMs(float value)
        {
            // A scheduled or paused song must keep its original audio/visual relationship.
            if (State == PlayState.Playing || State == PlayState.Paused || State == PlayState.Loading) return;
            audioOffsetMs = TimingCalibration.ClampOffset(value);
            PlayerPrefs.SetFloat(AudioOffsetPreferenceKey, audioOffsetMs);
            PlayerPrefs.Save();
        }

        public void ReturnToSelection()
        {
            if (IsTransitioning && State != PlayState.Loading) return;
            CancelTransition();
            if (showingError || !configured)
            {
                // Let the player choose another song before retrying failed chart/video
                // preparation. Reconfiguring the same selection here traps this button.
                source.Stop();
                hitSounds.Stop();
                backdrop.StopAndClear();
                // Cancel stuck preparation in both players so retrying this same song
                // starts a fresh request instead of inheriting the timed-out one.
                menus.Hide();
                showingError = false;
                State = PlayState.Ready;
                menus.ShowSelection();
                return;
            }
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
            if (applicationSuspended) return;
            Mouse mouse = Mouse.current;
            if (CanShowTouchFeedback && mouse != null && mouse.leftButton.wasPressedThisFrame && !HasTouchPressThisFrame())
                touchFeedback?.ShowTouch(mouse.position.ReadValue());
            Keyboard keyboard = Keyboard.current;
            if (IsTransitioning)
            {
                if (State == PlayState.Loading && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) ReturnToSelection();
                return;
            }
            if (showingError)
            {
                if (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
                    ReturnToSelection();
                return;
            }
            if (State == PlayState.Title)
            {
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
                else if (State == PlayState.Calibration) CloseTimingCalibration();
                else if (State == PlayState.Loading || State == PlayState.Results) ReturnToSelection();
                else TogglePause();
            }
            if (keyboard != null && keyboard.enterKey.wasPressedThisFrame)
            {
                if (State == PlayState.Settings) CloseSettings();
                else if (State == PlayState.Calibration) CloseTimingCalibration();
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
                double frameInputTime = time - (IsTutorial ? 0 : inputOffsetMs / 1000.0);
                foreach (var contact in heldTouches)
                {
                    TouchContact held = contact.Value;
                    // Flicks use only real event samples. Adding a frame-time sample
                    // would compress a subsequently delivered movement into that frame.
                    if (centerCharacterPointer != held.Pointer &&
                        (Session == null || float.IsNaN(Session.PointerTarget(held.Pointer, frameInputTime)))) continue;
                    held.SampleTime = Math.Max(held.SampleTime, frameInputTime);
                    MovePointerAtTime(held.Pointer, held.Position, held.SampleTime);
                }
                if (centerCharacterPointer.HasValue)
                    Session?.SustainSpecial(centerCharacterPointer.Value, CenterControlPosition, frameInputTime);
                else
                {
                    CenterControlPosition = CenterKeyboardPosition;
                    if (keyboard != null && keyboard.spaceKey.isPressed)
                        Session?.SustainSpecial(-102, CenterKeyboardPosition, frameInputTime);
                    else if (Session != null && Session.PointerIsSpecial(-102))
                        Session.Release(-102, frameInputTime);
                }
                // Desktop equivalent: keep the key beneath the moving path held, handing
                // over to the neighbouring key as the ribbon crosses a lane boundary.
                if (Session != null)
                    for (int lane = 0; lane < 5; lane++)
                    {
                        int pointer = -100 - lane;
                        float target = Session.PointerTarget(pointer, frameInputTime);
                        if (float.IsNaN(target)) continue;
                        int key = Mathf.Clamp(Mathf.RoundToInt(target), 0, 4);
                        float position = Session.PointerIsSpecial(pointer) ? CenterKeyboardPosition : target;
                        Session.Move(pointer, keyboard != null && keyboard[keys[key]].isPressed ? position : float.NaN, frameInputTime);
                    }
                Session?.Advance(frameInputTime);
                hitSounds.UpdateSpecial(Session, frameInputTime, hitSoundVolume, Time.unscaledDeltaTime);
                RenderNotes(time);
                if (IsTutorial) TickTutorial(time);
                else
                {
                    backdrop.Synchronize(time, true);
                    if (time >= MusicEndTime && (Session == null || Session.Complete)) FinishSong();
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
            IsTutorial ? FirstPlayLesson.Approach : DisplayApproach);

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
            heldTouches.Clear();
            sideGestureGrabs.Clear();
            CenterKeyboardPosition = CenterControlPosition;
            centerCharacterPointer = null; // Focus loss and pause require a fresh character grab.
            hitSounds.Stop();
            if (!MusicHasStarted(pausedTime)) source.Stop();
            else source.Pause();
            State = PlayState.Paused;
            backdrop.Pause();
            view.ShowPause(trackTitle);
            view.HideMenu();
            menus.ShowPause(trackTitle);
        }

        public void ResumeSong()
        {
            if (State != PlayState.Paused || applicationSuspended || !isActiveAndEnabled) return;
            // Restart only the current practice step after focus loss or a pause.
            if (IsTutorial) { BeginTutorialStep(); return; }
            startDsp = AudioSettings.dspTime - pausedTime;
            if (!MusicHasStarted(pausedTime))
            {
                source.timeSamples = 0;
                source.PlayScheduled(MusicStartDsp);
            }
            else source.UnPause();
            State = PlayState.Playing;
            BeginInputEpoch();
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

        private static bool HasTouchPressThisFrame()
        {
            // Touch simulation can report the same press as both a mouse click and a finger.
            foreach (InputDevice device in InputSystem.devices)
                if (device is Touchscreen screen)
                    foreach (TouchControl touch in screen.touches)
                        if (touch.press.wasPressedThisFrame) return true;
            return false;
        }

        private double ForegroundTime
        {
            get
            {
                double now = Time.realtimeSinceStartupAsDouble;
                return (applicationSuspended ? suspensionStarted : now) - suspendedDuration;
            }
        }

        private void UpdateApplicationSuspension()
        {
            bool suspended = applicationPaused || !applicationFocused || !isActiveAndEnabled;
            if (suspended != applicationSuspended)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (suspended) suspensionStarted = now;
                else suspendedDuration += now - suspensionStarted;
                applicationSuspended = suspended;
            }
            if (suspended)
            {
                touchFeedback?.ClearTouches();
                PauseSong();
            }
            menus?.Suspend(suspended);
        }

        private void OnApplicationPause(bool paused)
        {
            applicationPaused = paused;
            UpdateApplicationSuspension();
            if (paused) PlayerPrefs.Save();
        }

        private void OnApplicationFocus(bool focused)
        {
            applicationFocused = focused;
            UpdateApplicationSuspension();
        }
        private void OnDestroy()
        {
            InputSystem.onBeforeUpdate -= CaptureInputClock;
            InputSystem.onEvent -= ObserveTouchEvent;
            InputSystem.onAfterUpdate -= FinishInputUpdate;
            InputSystem.onDeviceChange -= OnTouchDeviceChange;
            touchInput?.Dispose();
            hitSounds?.Dispose();
            menus?.Dispose();
            transition?.Dispose();
            view?.Dispose();
            if (generatedClip != null) Destroy(generatedClip);
        }
    }
}
