using CrazyElevator.Shared;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using ElevatorMatchType = CrazyElevator.Match.ElevatorMatch;
using MatchController = CrazyElevator.Match.ElevatorMatch;

// --- from CrazyElevatorGame.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    public sealed partial class ElevatorManager : MonoBehaviour
    {
        [Header("Editable scene objects")]
        public ElevatorScene sceneView;
        // The phase controls input, animation, and whether the round clock runs.
        enum Phase { Intro, Countdown, Boarding, Closing, Closed, Moving, Docking, Opening, Results }
        const float DoorAnimationSeconds = .15f;
        const float PassengerBoardingSeconds = .1f;
        const float AutomaticBoardingSeconds = .35f;
        static readonly Color Ink = new Color32(43, 48, 78, 255);
        static readonly Color Teal = new Color32(75, 226, 202, 255);
        static readonly Color Cream = new Color32(255, 250, 234, 255);
        static readonly Color Coral = new Color32(255, 124, 104, 255);
        static readonly Color Sky = new Color32(112, 183, 255, 255);
        static readonly Color Gold = new Color32(255, 205, 82, 255);
        static readonly Color[] Palette =
        {
            new Color32(91, 168, 255, 255), Coral, Gold,
            new Color32(177, 120, 255, 255), new Color32(112, 204, 139, 255), new Color32(255, 154, 79, 255)
        };
        // Seven-segment order: top, upper-right, lower-right, bottom,
        // lower-left, upper-left, middle.
        static readonly bool[][] SevenSegmentDigits =
        {
            new[] { true,  true,  true,  true,  true,  true,  false }, // 0
            new[] { false, true,  true,  false, false, false, false }, // 1
            new[] { true,  true,  false, true,  true,  false, true  }, // 2
            new[] { true,  true,  true,  true,  false, false, true  }, // 3
            new[] { false, true,  true,  false, false, true,  true  }, // 4
            new[] { true,  false, true,  true,  false, true,  true  }, // 5
            new[] { true,  false, true,  true,  true,  true,  true  }, // 6
            new[] { true,  true,  true,  false, false, false, false }, // 7
            new[] { true,  true,  true,  true,  true,  true,  true  }, // 8
            new[] { true,  true,  true,  true,  false, true,  true  }  // 9
        };
        const float LedHorizontalLength = .17f;
        const float LedVerticalLength = .05f;
        const float LedSegmentThickness = .022f;
        const float LedSegmentDepth = .018f;
        const float LedSideOffset = .08f;
        const float LedRowOffset = .10f;
        const float LedDigitPitch = .24f;
        static readonly Color LedInactive = new Color32(44, 52, 61, 255);
        static readonly string[] FloorNames =
        {
            "LOBBY", "MAIL ROOM", "GARDENS", "OFFICES", "STUDIO", "CAFETERIA",
            "CANDY LOBBY", "SUGAR HALL", "ARCADE", "COTTON LOUNGE", "PARTY DECK", "BONBON BAR",
            "REEF LOBBY", "KELP HALL", "CORAL LAB", "PRESSURE LOCK", "SUB BAY", "TRENCH VIEW",
            "FOREST ENTRY", "MOSS PATH", "MUSHROOM GROVE", "FAIRY GLEN", "ANCIENT ROOTS", "MOONLIT WOODS",
            "SPACEPORT", "ORBITAL DECK", "LUNAR BAY", "STAR STATION", "NEBULA LAB", "ASTEROID BELT"
        };
        // Intro: the logo drops and the CRAZY stamp smashes on (0-3 s), then the
        // backdrop fades quickly into the game.
        const float IntroRevealStart = 3.05f;
        const float IntroRevealDuration = .45f;
        const float SessionFadeInSeconds = .7f;
        ElevatorRound round;
        Phase phase;
        float phaseTime, introTime, countdownTime, doors = 1;
        int lastCountdownNumber;
        float sessionFadeAlpha;
        bool paused, stampPlayed, roundStartMusicTransitionRequested;
        int passengerExitCount, kickoutCount;
        int travelStartCount, floorStopCount;
        string notice = "Welcome aboard. Your shift starts when you are ready.";

        // Bind editable scene objects, then start audio and a fresh round.
        void Awake()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
            Time.timeScale = 1f;
            EnsureManagers();
            SyncWorldFloorBands();
            round = CreateExtendedRound();
            if (!BindScene()) { enabled = false; return; }
            InitializeExtendedInterior();
            BindPhysicalCabin();
            SyncRoundWorldVisibility();
            InitializeAudio();
            ResetRouteLateral();
            phase = Phase.Intro;
            introTime = 0;
            sessionFadeAlpha = MenuManager.TransitionScreenIsBlack ? 0f : 1f;
            doors = 0;
            SetDoors(doors);
            SyncFigures(0);
            if (!MenuManager.TutorialWillStart && MusicManager.Instance != null
                && MusicManager.Instance.IsWaitingForSceneMusic)
                BeginPreRoundMusic();
        }

        // Advance gameplay each frame; menus and pause stop the clock.
        void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.IsAbilityIntroActor(this)) return;
            if (MenuManager.IsOpen) return;
            RefreshCabinCameraHome();
            sessionFadeAlpha = Mathf.MoveTowards(sessionFadeAlpha, 0f,
                CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime / SessionFadeInSeconds);
            if (dimensionRevealActive)
            {
                if (paused || Match != null && Match.Paused) return;
                TickDimensionReveal(CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime);
                return;
            }
            if (MenuManager.RoundPassengerIntroductionActive) return;
            // Countdown must keep advancing before the duel marks itself Running.
            if (Match != null && !Match.Running
                && phase != Phase.Intro && phase != Phase.Countdown) return;
            if (Match != null && Match.Paused) return;
            if (!MenuManager.TutorialActive && activeEncounterCard != null && SeatControls.ConfirmPressed)
            {
                AdvanceEncounterCardAfterConfirmation();
                encounterConfirmationConsumedFrame = Time.frameCount;
            }
            var inputManager = InputManager.Instance;
            InputManager.SeatInput input = SeatControls;
            bool menu = phase == Phase.Results;
            if (extendedInterior && inputManager != null)
            {
                if (Match == null && menu && input.StartPressed) { StartOrContinue(); return; }
            }
            if (phase == Phase.Intro)
            {
                // Update is gated while the mode menu is open, so the intro
                // starts when the player chooses a mode rather than behind it.
                introTime += CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime;
                // Any confirm skips straight to the zoom into the game.
                if (introTime > .3f && introTime < IntroRevealStart && !IsNpc
                    && (SeatControls.ConfirmPressed || SeatControls.StartPressed))
                    introTime = IntroRevealStart;
                if (!stampPlayed && introTime >= 1.12f) { stampPlayed = true; Play(stamp); }
                // The intro is a 2D title sequence; the 3D doors simply start open.
                SetDoors(1f);
                if (introTime >= IntroRevealStart + IntroRevealDuration + .15f)
                {
                    introTime = 0;
                    SetDoors(1);
                    if (MenuManager.TutorialActive || Match != null)
                        phase = Phase.Boarding;
                    else
                        BeginRoundIntroduction();
                }
                return;
            }
            if (phase == Phase.Countdown)
            {
                if (paused) return;
                countdownTime += CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime;
                int number = 3 - Mathf.FloorToInt(countdownTime);
                if (Seat == 0 && number > 0 && number != lastCountdownNumber)
                {
                    lastCountdownNumber = number;
                    SfxManager.Instance?.PlayCountdownNumber(number);
                }
                if (countdownTime >= 3f)
                {
                    if (!roundStartMusicTransitionRequested)
                    {
                        roundStartMusicTransitionRequested = true;
                        MusicManager.Instance?.PlayRoundTheme();
                    }
                    if (MusicManager.Instance != null && MusicManager.Instance.ThemeTransitionActive) return;
                    countdownTime = 0f;
                    phase = Phase.Boarding;
                    phaseTime = 0f;
                    SetDoors(1f);
                    if (Seat == 0 || Match == null)
                        GameManager.Instance?.ShowGameplayStartCue();
                }
                return;
            }
            // The CPU's intro may finish behind the tutorial, but its shift
            // must not consume time or passengers until the tutorial ends.
            if (IsNpc && MenuManager.TutorialActive
                && (Match == null || !Match.IsTutorialCollisionParticipant(this))) return;
            // Pause / mute are owned by GameManager + MusicManager for the player seat.
            if (Match == null && IsNpc && inputManager != null && input.PausePressed && phase != Phase.Results)
                paused = !paused;
            if (Match == null && inputManager != null && input.StartPressed && menu) { StartOrContinue(); return; }
            if (paused || phase == Phase.Results) return;
            // A scene/domain reload can run one Update before the fresh round
            // has been created. Wait for initialization instead of spamming a
            // NullReferenceException from the gameplay tick.
            if (round == null) return;
            TickEncounterCards(Time.deltaTime);
            float dt = Time.deltaTime;
            collisionSlowTimer = Mathf.Max(0f, collisionSlowTimer - dt);
            collisionRecoilTimer = Mathf.Max(0f, collisionRecoilTimer - dt);
            if (collisionRecoilTimer <= 0f) strongCollisionRecoil = false;
            collisionImpact = Mathf.Max(0f, collisionImpact - dt * 1.8f);
            bouncerImpact = Mathf.Max(0f, bouncerImpact - dt * 3.5f);
            TickHazardTimers(dt);
            UpdateShaftHazards(dt);
            CheckWorldEventHit();
            UpdateShaftCrowd(dt);
            // Both cars may stop at one floor, but its shared waiting queue
            // should lose patience only once per frame.
            bool tickWaiting = Seat == 0 || Match == null || Match.player == null
                || !Match.player.AtStop || Match.player.DiscreteFloor != round.Floor
                || Match.player.DiscreteStop != round.Stop;
            int waitingMisses = MenuManager.TutorialActive
                ? 0 : round.Tick(dt, phase == Phase.Boarding, tickWaiting);
            UpdateBabyComboFeedback(dt);
            if (waitingMisses > 0 && Match != null)
            {
                ElevatorManager other = Seat == 0 ? Match.Rival : Match.player;
                if (other != null && other.AtStop && other.DiscreteFloor == round.Floor
                    && other.DiscreteStop == round.Stop)
                {
                    other.round.AddWaitingMisses(waitingMisses);
                    other.ShowScorePenalty("PASSENGER LEFT", ElevatorRound.WaitingTimeoutPenalty * waitingMisses);
                }
            }
            if (waitingMisses > 0)
                ShowScorePenalty("PASSENGER LEFT", ElevatorRound.WaitingTimeoutPenalty * waitingMisses);
            elevatorSpeechTime = Mathf.Max(0, elevatorSpeechTime - dt);
            // End before accepting another drop-off, even if an exit animation
            // is still running. The score is locked when the clock reaches zero.
            if (!MenuManager.TutorialActive && round.Finished)
            {
                phase = Phase.Results;
                SelectRider(null);
                ClearHandymanRepair();
                ClearInteriorTransfers(); ClearKicks(); exiting.Clear();
                if (Match == null) PlayEndingDrum();
                ResetCameraMotion();
                session?.NotifyVictory();
                return;
            }
            // Process the player's action before advancing door/travel animation.
            if (!IsNpc)
            {
                bool tutorialInputLocked = MenuManager.TutorialActive
                    && InputManager.Instance != null
                    && InputManager.Instance.IsTutorialInputLocked(Seat);
                if (tutorialInputLocked)
                    SelectRider(null);
                else
                {
                    UpdatePassengerSelection();
                    HandleInteriorController(dt);
                }
            }
            if (phase == Phase.Moving || phase == Phase.Docking) AdvanceBuildingTravel(dt);
            else
            {
                phaseTime += dt;
                if (phase == Phase.Closing)
                {
                    doors = 1 - Mathf.Clamp01(phaseTime / DoorAnimationSeconds);
                    if (phaseTime >= DoorAnimationSeconds) { doors = 0; BeginBuildingTravel(); }
                }
                else if (phase == Phase.Opening)
                {
                    doors = Mathf.Clamp01(phaseTime / DoorAnimationSeconds);
                    if (phaseTime >= DoorAnimationSeconds) { phase = Phase.Boarding; phaseTime = 0; destination = -1; }
                }
                else if (phase == Phase.Boarding) TickAutoDropOff(dt);
            }
            TickBoardingDoors(dt);
            TickAutoBoarding(dt);
            if (phase == Phase.Boarding && phaseTime >= BoardingDurationAtCurrentFloor()
                && MenuManager.TutorialAllowsAutoDeparture(this)
                && autoBoardWait <= 0f && boardingTransfers.Count == 0 && exiting.Count == 0
                && !HasPendingPassengerArrivalAtCurrentStop())
                AutoDepartAfterTimeout();
            UpdateThemeMusic();
            SetDoors(doors);
            SyncFigures(dt);
            if (phase != Phase.Moving) AccumulateRust(dt);
            UpdateInteriorPersona(dt);
        }

        // Solo practice follows the same world rotation; duels advance in ElevatorMatch.
        void StartOrContinue()
        {
            session?.AdvanceRound();
            Restart();
            BeginRoundIntroduction();
        }

        // Start the real solo round after practice, or restart from the pause menu.
        public void StartSoloRound()
        {
            session?.ResetMatchProgress();
            Restart();
            BeginRoundIntroduction();
        }

        // Clear old rider state and reset the shift.
        void Restart() => RestartWithPool(null);

        void RestartWithPool(ElevatorRound sharedPool)
        {
            CancelPassengerDrag();
            SelectRider(null);
            ClearHandymanRepair();
            ClearInteriorTransfers();
            ClearKicks();
            ClearPatienceBars();
            ClearSpeechBubbles();
            ResetBabyComboFeedback();
            foreach (var marker in floorMarkers.Values)
                if (marker != null && marker.Root) Destroy(marker.Root.gameObject);
            floorMarkers.Clear();
            foreach (var f in figures.Values) Destroy(f.gameObject); figures.Clear(); idleBobOffsets.Clear();
            ClearShaftCrowd();
            passengerEffects.Clear();
            bubbles.Clear(); destinationTags.Clear(); cabinPositions.Clear(); cabinTileRuns.Clear(); exiting.Clear(); exitStarts.Clear();
            sharedPickupDepartures.Clear(); riderHits.Clear();
            selectedRider = null; pendingSelectionAfterBoarding = null; selectFirstWaitingWhenAvailable = false;
            round = CreateExtendedRound();
            if (sharedPool != null) round.SharePassengerPoolWith(sharedPool, Seat);
            else if (MenuManager.TutorialActive && Match != null) round.RevealPracticeQueue(2);
            else if (Match != null && Match.HasCompetitiveOpponent) round.EnableDuelPickups();
            ResetBoardingDoors();
            OpenFrontDoor();
            phase = Phase.Boarding; paused = false; phaseTime = 0; doors = 1;
            // MusicManager owns fresh-round handoffs, so a second local fade
            // must not delay the reveal after the theme changes.
            sessionFadeAlpha = 0f;
            leftDoor.gameObject.SetActive(false); rightDoor.gameObject.SetActive(false);
            SetFloorDisplayText(ElevatorRound.FloorNumber(round.Floor).ToString());
            if (floorLedDigits != null) floorLedDigits.localPosition = floorLedDigitsHome;
            arrivalImpact = 0; ResetCameraMotion(); selectedFloor = -1; destination = -1;
            ClearActionFeedback();
            ResetBuildingTravel();
            cameraFramingFrame = -1;
            SyncRoundWorldVisibility();
            cabinFramingReady = cameraViewReady = false;
            ResetDimensionReveal();
            ResetEncounterCards();
            passengerExitCount = kickoutCount = 0;
            travelStartCount = floorStopCount = 0;
            RefreshFloorButtons(); SetControlStatus("READY"); notice = MenuManager.TutorialActive
                ? "Passengers board automatically. Hold " + GameplayVerticalKeys + " to move; release to brake."
                : "Front door open. Passengers board automatically.";
            SyncFigures(0); UpdateInteriorPersona(0); Play(chime);
        }

    }
}

// --- from SceneBindings.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    public sealed partial class ElevatorManager
    {
        // Both cameras observe this cabin on the actual moving car. The rear
        // wall is cut away only for the exterior camera, like a dollhouse.
        float PhysicalCabinScale => stage.localScale.x;
        // Riders inside the shared-shaft cutaway need to read clearly at game
        // camera distance. Waiting crowds use their own overview scale below.
        const float PassengerVisualScale = 1.6f;
        const float ShaftPassengerVisualScale = 1.7f;
        const float OverviewPassengerVisualScale = 4.6f;
        Quaternion PhysicalCabinRotation => stage.localRotation;
        // Frame the usable floor and entrances. The cutaway's near upper corners
        // can extend off-screen without shrinking the floor to fit an empty box.
        static readonly Vector3[] CabinFramingPoints =
        {
            new Vector3(-2.95f, .02f, .02f), new Vector3(2.95f, .02f, .02f),
            new Vector3(-2.95f, .02f, 5.2f), new Vector3(2.95f, .02f, 5.2f),
            new Vector3(-2.95f, 3.55f, 0f), new Vector3(2.95f, 3.55f, 0f),
            new Vector3(-3f, 3.55f, 2.58f), new Vector3(3f, 3.55f, 2.58f)
        };
        Vector3 cabinCameraHome, authoredCabinCameraHome;
        Quaternion cabinCameraHomeRotation;
        bool cabinFramingReady;

        Vector3 PhysicalCabinOrigin(float x, int floor)
            => new Vector3(x, floor * ShaftFloorHeight + 1.4f, -.8f) + stage.localPosition;

        void BindPhysicalCabin()
        {
            // The prefab already contains the moving cabin, camera and lights.
            // Read its authored pose without rebuilding or repositioning the set.
            cabinCameraHome = authoredCabinCameraHome = eye.transform.localPosition;
            cabinCameraHomeRotation = eye.transform.localRotation;
            CacheExteriorCollisionSize();
            RefreshCabinCameraHome();
        }

        void RefreshCabinCameraHome()
        {
            if (stage == null || eye == null) return;
            cameraHome = stage.TransformPoint(cabinCameraHome);
            cameraHomeRotation = stage.rotation * cabinCameraHomeRotation;
        }

        // Keep the cabin large and stable as waiting passengers board or leave.
        // Viewport changes still reframe smoothly for solo, split screen and PIP.
        void FrameCabinDoorways(float dt, float seatAspect)
        {
            Vector3 home = authoredCabinCameraHome;
            Quaternion inverse = Quaternion.Inverse(cabinCameraHomeRotation);
            float vertical = Mathf.Tan(eye.fieldOfView * .5f * Mathf.Deg2Rad) * .94f;
            // Prepare the final cabin framing while the doors open, before the
            // wide preview grows into a narrower split-screen seat.
            bool atLanding = phase == Phase.Opening || phase == Phase.Boarding || phase == Phase.Closing;
            float aspect = atLanding ? Mathf.Min(eye.aspect, seatAspect) : eye.aspect;
            float horizontal = vertical * Mathf.Max(.1f, aspect);
            float pullback = 0f;
            foreach (Vector3 point in CabinFramingPoints)
            {
                Vector3 offset = inverse * (point - home);
                pullback = Mathf.Max(pullback, Mathf.Max(Mathf.Abs(offset.x) / horizontal - offset.z,
                    Mathf.Abs(offset.y) / vertical - offset.z));
            }
            // Give the passenger view a little more breathing room once the
            // elevator is at a landing, especially in a narrow split-screen seat.
            if (atLanding) pullback *= 1.1f;
            Vector3 target = home - cabinCameraHomeRotation * Vector3.forward * pullback;
            cabinCameraHome = cabinFramingReady ? SmoothCabinHome(cabinCameraHome, target, dt) : target;
            cabinFramingReady = true;
        }

        static Vector3 SmoothCabinHome(Vector3 current, Vector3 target, float dt)
            => Vector3.Lerp(current, target, 1f - Mathf.Exp(-8f * Mathf.Max(0f, dt)));

        // Read the scene's Inspector references; never regenerate its geometry.
        bool BindScene()
        {
            if (sceneView == null || sceneView.cabin == null || sceneView.cabinCamera == null
                || sceneView.leftDoor == null || sceneView.rightDoor == null
                || sceneView.floorDisplay == null || sceneView.exteriorCamera == null
                || sceneView.exteriorCar == null || sceneView.passingLights == null)
            {
                Debug.LogError("The Main scene needs its Elevator Scene references assigned in the Inspector.", this);
                return false;
            }
            if (sceneView.cabin.parent != sceneView.exteriorCar
                || sceneView.cabinCamera.transform.parent != sceneView.cabin)
            {
                Debug.LogError("Mount the cabin under Gameplay elevator and its Cabin camera under the cabin in the saved prefab.", this);
                return false;
            }
            stage = sceneView.cabin;
            eye = sceneView.cabinCamera;
            leftDoor = sceneView.leftDoor; rightDoor = sceneView.rightDoor;
            MakeBoardingDoorTransparent(leftDoor);
            MakeBoardingDoorTransparent(rightDoor);
            MakeBoardingDoorTransparent(sceneView.leftSideDoor);
            MakeBoardingDoorTransparent(sceneView.rightSideDoor);
            scenery = sceneView.passingLights;
            floorSign = sceneView.floorDisplay;
            foreach (TextMesh label in sceneView.GetComponentsInChildren<TextMesh>(true))
                GameTypography.Apply(label, true);
            // A rival's complete car is moved into the shared world before Awake.
            if (!stage.IsChildOf(sceneView.transform))
                foreach (TextMesh label in stage.GetComponentsInChildren<TextMesh>(true))
                    GameTypography.Apply(label, true);
            floorSignHome = floorSign.transform.localPosition;
            cabinCameraDepth = eye.depth;
            cameraHome = eye.transform.position;
            cameraHomeRotation = eye.transform.rotation;
            exteriorCamera = sceneView.exteriorCamera;
            exteriorCar = sceneView.exteriorCar;
            exteriorCarHomeRotation = exteriorCar.localRotation;
            eye.gameObject.SetActive(true); eye.enabled = true;
            eye.targetTexture = null;
            exteriorCamera.enabled = false;
            if (sceneView.clearCamera != null) sceneView.clearCamera.enabled = true;
            if (sceneView.lights != null)
                foreach (var light in sceneView.lights) if (light != null) light.enabled = true;

            // The action is Inspector data, independent of the button's appearance.
            foreach (var button in stage.GetComponentsInChildren<ElevatorButton>(true))
            {
                var collider = button.GetComponent<Collider>();
                if (button.action == ElevatorButton.Action.Open) openButtons.Add(collider);
                else if (button.action == ElevatorButton.Action.Close) closeButtons.Add(collider);
                else
                {
                    floorButtons[collider] = button.floor;
                    floorButtonVisuals[button.floor] = button.highlight;
                }
            }
            foreach (var display in sceneView.controlDisplays)
                if (display != null) controlStatuses.Add(display);
            RefreshFloorButtons();
            return true;
        }
    }
}

// --- from BuildingTravel.cs ---
namespace CrazyElevator.Managers
{
    public sealed partial class ElevatorManager
    {
        [Header("Building travel")]
        [Tooltip("Initial travel speed in the office world, in floors per second.")]
        [Range(.2f, 2f)] public float floorsPerSecond = .85f;
        [Tooltip("Initial travel speed in the cotton candy world, in floors per second.")]
        [Range(.2f, 2f)] public float candyFloorsPerSecond = 1.25f;
        [Tooltip("Initial travel speed in the underwater world before rust slows the elevator.")]
        [Range(.2f, 2f)] public float underwaterFloorsPerSecond = .6f;
        [Min(.1f)] public float boostAcceleration = .95f;
        [Min(.2f)] public float maximumTravelSpeed = 1.9f;
        [Range(.1f, .4f)] public float stopWindow = .24f;
        [Header("Handling feel")]
        [SerializeField, Range(.05f, 1.2f), Tooltip("Seconds to reach cruising speed from a standstill.")]
        float launchSeconds = .22f;
        [SerializeField, Range(.05f, .8f), Tooltip("Seconds to brake from cruising speed to a stop after releasing.")]
        float brakeSeconds = .2f;
        [SerializeField, Range(.05f, .6f), Tooltip("Seconds to stop and reverse when steering the other way.")]
        float turnaroundSeconds = .16f;
        [SerializeField, Range(1f, 4f), Tooltip("How much harder boost pushes than normal acceleration.")]
        float boostAccelerationScale = 2.2f;
        [SerializeField, Range(0f, .4f), Tooltip("Leave a landing this soon when a direction is already held.")]
        float heldDepartureSeconds = .1f;
        float travelFloor, dockingStart, dockingSeconds = .45f;
        // Riders for this floor walk out on their own, one after another.
        const float AutoDropOffSpacing = .05f;
        float autoDropOffWait;
        int travelDirection = 1;
        float travelVelocity, boostAxis;
        float collisionSlowTimer, collisionRecoilTimer, collisionImpact, bouncerImpact;
        bool strongCollisionRecoil;
        bool tutorialPassengerView;
        bool boostHeld;
        readonly HashSet<int> passedFloors = new HashSet<int>();
        bool BuildingView => phase == Phase.Moving || phase == Phase.Docking || phase == Phase.Opening;
        bool DisplayBuildingView => BuildingView
            && !(MenuManager.TutorialActive && tutorialPassengerView);
        int MinTravelFloor => round != null ? round.MinFloor : 0;
        int MaxTravelFloor => round != null ? round.MaxUnlockedFloor : ElevatorRound.Floors - 1;
        int NearbyFloor => Mathf.Clamp(Mathf.RoundToInt(travelFloor), MinTravelFloor, MaxTravelFloor);
        bool CanStopAtFloor => phase == Phase.Moving
            && NearbyFloor <= MaxTravelFloor
            && Mathf.Abs(travelFloor - NearbyFloor) <= stopWindow;

        void CloseAndTravel()
        {
            if (phase != Phase.Boarding) return;
            // Nobody rides past their own floor: send any remaining riders out first.
            while (DropOffNextRider(true)) { }
            CloseRequestedBoardingDoors();
            travelStartCount++;
            SelectRider(null);
            travelFloor = round.Floor;
            if (round.Floor == MinTravelFloor) travelDirection = 1;
            if (round.Floor >= MaxTravelFloor) travelDirection = -1;
            destination = -1; phase = Phase.Closing; phaseTime = 0;
            notice = "Doors closing. Passenger stops happen automatically. Steer with "
                + GameplayVerticalKeys + ".";
            Play(click);
        }
        float lastDepartureTime = -10f;

        float NearestFloorGap(float floor) => Mathf.Abs(Mathf.Round(floor) - floor);
        int NearestFloorDirection(float floor)
        {
            int nearest = Mathf.Clamp(Mathf.RoundToInt(floor), MinTravelFloor, MaxTravelFloor);
            return nearest >= floor ? 1 : -1;
        }

        // Riders this car could have boarded at the landing it just left but did
        // not (e.g. no cabin space). They cannot pull it back to that landing,
        // which would loop dock/depart forever; a newly arrived rider still can.
        readonly HashSet<CrazyElevator.Shared.Rider> leftBehindRiders = new HashSet<CrazyElevator.Shared.Rider>();

        void BeginBuildingTravel()
        {
            lastDepartureTime = Time.time;
            leftBehindRiders.Clear();
            foreach (CrazyElevator.Shared.Rider rider in round.Riders)
                if (round.IsOffered(rider) && AtPickupLane(rider)) leftBehindRiders.Add(rider);
            passedFloors.Clear(); passedFloors.Add(round.Floor);
            int missed = round.LeaveFloor();
            if (missed > 0)
                ShowScorePenalty("MISSED STOP", ElevatorRound.MissedStopPenalty * missed);
            travelFloor = round.Floor;
            // Closing the doors does not start the car by itself. Players (and
            // the CPU driver) must hold a direction to travel.
            travelVelocity = 0f;
            boostAxis = 0; boostHeld = false;
            PrepareRouteDeparture();
            phase = Phase.Moving; phaseTime = 0; destination = -1;
            notice = "Hold " + GameplayVerticalKeys + " to move. Release to brake. "
                + "Passenger stops happen automatically.";
        }
        // Stop works anywhere: close to a floor it docks there, otherwise the car
        // glides on into the next floor ahead (staying on its side track).
        int GlideStopFloor()
        {
            if (railRiding || Mathf.Abs(travelFloor - NearbyFloor) <= stopWindow) return NearbyFloor;
            int ahead = travelVelocity > .05f ? Mathf.CeilToInt(travelFloor)
                : travelVelocity < -.05f ? Mathf.FloorToInt(travelFloor) : NearbyFloor;
            float bottom = MinTravelFloor, top = MaxTravelFloor;
            if (TryGetVerticalTrack(RouteLateralX, travelFloor, out _, out float trackBottom, out float trackTop))
            {
                bottom = trackBottom;
                top = Mathf.Min(top, trackTop);
            }
            if (ahead < bottom || ahead > top) ahead = NearbyFloor;
            return Mathf.Clamp(ahead, Mathf.CeilToInt(bottom), Mathf.FloorToInt(top));
        }

        void RequestFloorStop()
        {
            if (phase != Phase.Moving) return;
            if (strongCollisionRecoil && collisionRecoilTimer > 0f) return;
            int target = GlideStopFloor();
            int stop = NearestStop(RouteLateralX);
            if (!MenuManager.TutorialAllowsStopAt(this, target, stop))
            {
                notice = stop == CenterStop ? "Not this floor. Keep going." : "Steer toward the center stop.";
                ShowActionFeedback(stop != CenterStop ? "RETURN TO THE SHAFT" : "KEEP GOING", false);
                Play(buzz);
                return;
            }
            floorStopCount++;
            // Ease out from the current speed so the car visibly brakes into the floor
            // and slides sideways onto the nearest stop.
            float distance = Mathf.Abs(target - travelFloor);
            dockingSeconds = Mathf.Clamp(2f * distance / Mathf.Max(.8f, RouteSpeed), .22f, .5f);
            BeginStopLineUp(stop);
            destination = target; dockingStart = travelFloor;
            travelVelocity = 0; boostAxis = 0; boostHeld = false;
            phase = Phase.Docking; phaseTime = 0;
            notice = "Stopping at " + StopTag(destination, dockingStop) + "."; Play(click);
        }
        void AdvanceBuildingTravel(float dt)
        {
            if (dt <= 0) return;
            if (phase == Phase.Docking)
            {
                phaseTime += dt;
                float glide = Mathf.Clamp01(phaseTime / dockingSeconds);
                float eased = 1f - (1f - glide) * (1f - glide);
                travelFloor = Mathf.Lerp(dockingStart, destination, eased);
                LineUpWithStop(eased);
                if (phaseTime >= dockingSeconds)
                {
                    travelFloor = destination;
                    LineUpWithStop(1f);
                    int waiting = round.Arrive(destination, dockingStop);
                    WarnWrongPickupLane();
                    DiscoverWorld(BandForFloor(destination));
                    SetFloorDisplayText(ElevatorRound.FloorNumber(destination).ToString());
                    phase = Phase.Opening; phaseTime = 0;
                    OpenFrontDoor();
                    autoDropOffWait = 0f;
                    Play(round.Floor == candyStartsAtFloor && candyWorldDingSfx != null
                        ? candyWorldDingSfx : ding);
                    notice = waiting > 0 ? "Riders for this stop are getting off."
                        : "Passengers board through the front door.";
                    UpdateInteriorPersona(0);
                }
                return;
            }
            if (phase != Phase.Moving) return;
            BeginRouteFrame(dt);
            // Small integration steps make acceleration independent of frame rate and respect world boundaries.
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120));
            float step = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                AdvanceTravelStep(step);
                if (phase != Phase.Moving || AutoStopAtDestination()) break;
            }
            EndRouteFrame(dt);
            CheckHazardHits();
            SetFloorDisplayText(ElevatorRound.FloorNumber(NearbyFloor).ToString());
        }

        void AdvanceTravelStep(float dt)
        {
            if (Match != null && !Match.TutorialCollisionTravelAllowed(this))
            {
                travelVelocity = 0f;
                return;
            }
            AccumulateRust(dt);
            if (railRiding) { AdvanceRailStep(dt); return; }
            float before = travelFloor;
            float oldVelocity = collisionRecoilTimer > 0f && strongCollisionRecoil
                ? travelVelocity : Mathf.Clamp(travelVelocity, -SpeedLimit, SpeedLimit);
            if (collisionRecoilTimer > 0f)
                travelVelocity = oldVelocity; // Let the cars visibly separate before player/NPC thrust resumes.
            else if (Mathf.Abs(boostAxis) > .25f)
            {
                int inputDirection = boostAxis > 0f ? 1 : -1;
                travelVelocity = boostHeld
                    ? ApplyBoost(oldVelocity, inputDirection, dt)
                    : EaseTowardCruise(oldVelocity, inputDirection, dt);
            }
            else if (!IsNpc && pendingRailDirection != 0 && Mathf.Abs(oldVelocity) > .05f)
                // A/D held on a track: glide on to the next floor rail instead of braking short of it.
                travelVelocity = EaseTowardCruise(oldVelocity, oldVelocity > 0f ? 1 : -1, dt);
            else if (!IsNpc && pendingRailDirection != 0 && NearestFloorGap(before) > .02f)
                // A/D pressed while stopped between floors: slide to the nearest
                // floor, where the rail turn catches. Sideways moves never stall.
                travelVelocity = EaseTowardCruise(oldVelocity, NearestFloorDirection(before), dt);
            else travelVelocity = EaseTowardStop(oldVelocity, dt);
            float candidate = Mathf.Clamp(before + (oldVelocity + travelVelocity) * .5f * dt, MinTravelFloor, MaxTravelFloor);
            // Hold at the practice passenger's floor, then use the normal automatic stop flow.
            if (OnMainShaft(RouteLateralX) && MenuManager.TryGetTutorialStopFloor(this, out int tutorialFloor)
                && ReachedTutorialTarget(before, candidate, tutorialFloor))
            {
                travelFloor = tutorialFloor;
                travelVelocity = boostAxis = 0f;
                boostHeld = false;
                ClearRouteTurns();
                RequestFloorStop();
                return;
            }
            candidate = ConstrainToRoute(before, candidate, ref travelVelocity);
            travelFloor = Match != null
                ? Match.ConstrainTravel(this, before, candidate, ref travelVelocity)
                : candidate;
            travelFloor = Mathf.Clamp(travelFloor, MinTravelFloor, MaxTravelFloor);
            Match?.EvaluateJunction(this, before, travelFloor);
            if (travelFloor <= MinTravelFloor && travelVelocity < 0 || travelFloor >= MaxTravelFloor && travelVelocity > 0) travelVelocity = 0;
            int motionDirection = travelFloor >= before ? 1 : -1;
            // A skipped floor counts only after leaving its stopping window; docking there never incurs a missed-stop penalty.
            // Only riders whose stop is on this track complain.
            int passingStop = StopOnTrack(RouteLateralX);
            for (int floor = 0; floor < ElevatorRound.Floors; floor++)
            {
                float edge = floor + motionDirection * stopWindow;
                bool crossed = motionDirection > 0 ? before <= edge && travelFloor > edge : before >= edge && travelFloor < edge;
                if (!crossed || !passedFloors.Add(floor) || passingStop < 0) continue;
                int dockedFloor = round.Floor, dockedStop = round.Stop;
                round.Floor = floor; round.Stop = passingStop;
                int missed = round.LeaveFloor();
                round.Floor = dockedFloor; round.Stop = dockedStop;
                if (missed > 0)
                    ShowScorePenalty("MISSED STOP", ElevatorRound.MissedStopPenalty * missed);
            }
            if (!railRiding && Mathf.Approximately(before, travelFloor))
                notice = "End of track. " + GameplayHorizontalKeys + " takes this floor's rail. "
                    + "Reverse or switch tracks to find the next passenger.";
        }

        static bool ReachedTutorialTarget(float before, float after, float target)
            => Mathf.Approximately(before, target)
                || (before < target ? after >= target : after <= target);

        void ResetBuildingTravel()
        {
            travelFloor = round.Floor; travelDirection = 1; destination = -1; passedFloors.Clear();
            travelVelocity = boostAxis = rustExposure = 0; boostHeld = false;
            underwaterFloodTime = 0f;
            underwaterFloodLevel = 0f;
            observedRustStage = 0;
            routeBoostPulse = 0f;
            collisionSlowTimer = collisionRecoilTimer = collisionImpact = bouncerImpact = 0;
            strongCollisionRecoil = false;
            hazardCooldown = carSpin = abilityFeedbackTime = 0f;
            ResetRivalry();
            ResetRattle();
            ResetPerformance();
            ResetWorldEvent();
            if (WorldOwner == this)
                foreach (var hazard in hazards) hazard.Stunned = 0f;
            ResetRouteLateral();
            SelectRider(null); controllerSelection = false; lastSelectionDirection = Vector2.zero;
        }
    }
}

// --- from ElevatorMovement.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    // Door timing, floor selection, travel and camera movement.
    public sealed partial class ElevatorManager
    {
        // State owned by this part of the prototype.
        float travelDuration;
        float arrivalImpact;
        float travelShakeBlend;
        Vector3 cameraHome;
        Quaternion cameraHomeRotation;
        float cabinCameraDepth;
        int destination, origin;
        int selectedFloor = -1;

        // Slow an animation near its end.
        float EaseOut(float value)
        {
            value = Mathf.Clamp01(value);
            return 1 - Mathf.Pow(1 - value, 3);
        }

        readonly Dictionary<Material, Material> transparentDoorMaterials = new Dictionary<Material, Material>();

        // Clone only door materials so walls sharing the authored material stay solid.
        void MakeBoardingDoorTransparent(Transform door)
        {
            if (door == null) return;
            foreach (Renderer renderer in door.GetComponentsInChildren<Renderer>(true))
            {
                // Only the physical door surfaces fade; keep printed numbers legible.
                if (renderer.GetComponent<TextMesh>() != null) continue;
                Material[] panels = renderer.sharedMaterials;
                for (int i = 0; i < panels.Length; i++)
                {
                    Material source = panels[i];
                    if (source == null) continue;
                    if (!transparentDoorMaterials.TryGetValue(source, out Material glass))
                    {
                        glass = new Material(source) { name = source.name + " (50% door)" };
                        Color tint = glass.HasProperty("_BaseColor")
                            ? glass.GetColor("_BaseColor") : glass.color;
                        tint.a = .5f;
                        if (glass.HasProperty("_BaseColor")) glass.SetColor("_BaseColor", tint);
                        if (glass.HasProperty("_Color")) glass.SetColor("_Color", tint);
                        glass.SetOverrideTag("RenderType", "Transparent");
                        if (glass.HasProperty("_Surface")) glass.SetFloat("_Surface", 1f);
                        if (glass.HasProperty("_Mode")) glass.SetFloat("_Mode", 3f);
                        glass.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        glass.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        glass.SetInt("_ZWrite", 0);
                        glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        glass.EnableKeyword("_ALPHABLEND_ON");
                        glass.DisableKeyword("_ALPHATEST_ON");
                        glass.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        glass.SetShaderPassEnabled("ShadowCaster", false);
                        glass.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                        transparentDoorMaterials.Add(source, glass);
                    }
                    panels[i] = glass;
                }
                renderer.sharedMaterials = panels;
            }
        }

        // Slide both doors; 0 is shut and 1 is open.
        void SetDoors(float openness)
        {
            doors = Mathf.Clamp01(openness);
            if (leftDoor == null || rightDoor == null) return;
            float front = phase == Phase.Intro ? doors : boardingDoorOpenness;
            leftDoor.localPosition = sceneView.leftDoorClosed + Vector3.left * (front * sceneView.doorTravel);
            rightDoor.localPosition = sceneView.rightDoorClosed + Vector3.right * (front * sceneView.doorTravel);
            leftDoor.gameObject.SetActive(front < .98f); rightDoor.gameObject.SetActive(front < .98f);
            UpdateBoardingDoorFrames();
        }

        // Show each passing floor with a small pulse.
        void AnimateFloorIndicator()
        {
            int distance = Mathf.Abs(destination - origin);
            if (distance == 0) return;
            float progress = Mathf.Clamp01(phaseTime / Mathf.Max(.01f, travelDuration));
            float exactStep = progress * distance;
            int completedStep = Mathf.Min(distance, Mathf.FloorToInt(exactStep + .001f));
            int direction = destination > origin ? 1 : -1;
            int shownFloor = origin + direction * completedStep;
            float betweenFloors = exactStep - completedStep;
            float pulse = Mathf.Sin(Mathf.Clamp01(betweenFloors) * Mathf.PI);
            SetFloorDisplayText(ElevatorRound.FloorNumber(shownFloor).ToString());
            if (floorLedDigits != null)
                floorLedDigits.localPosition = floorLedDigitsHome + Vector3.up * (.035f * pulse);
        }

        // Apply travel vibration or an arrival bump.
        void UpdateRideMotion(float dt)
        {
            if (eye == null) return;
            bool animateCamera = sceneView.autoFrameCabin && sceneView.cabinCameraShake;
            if (phase == Phase.Moving)
            {
                float speed = Mathf.InverseLerp(0, Mathf.Max(.01f, SpeedLimit), RouteSpeed);
                travelShakeBlend = Mathf.MoveTowards(travelShakeBlend, Mathf.Lerp(.35f, 1f, speed), dt * 2.5f);
                if (!animateCamera) { ResetCameraMotion(); return; }
                float strength = cabinTravelShake * travelShakeBlend;
                float clock = CrazyElevator.Trailer.TrailerTime.UnscaledTime;
                Vector3 localShake = new Vector3(Mathf.Sin(clock * 23f), Mathf.Sin(clock * 31f) * .7f, 0) * strength;
                eye.transform.localPosition = cabinCameraHome + cabinCameraHomeRotation * localShake;
                eye.transform.localRotation = cabinCameraHomeRotation * Quaternion.Euler(
                    Mathf.Sin(clock * 17f) * strength * 12f, 0, Mathf.Sin(clock * 19f) * strength * 9f);
                return;
            }
            travelShakeBlend = 0;
            if (arrivalImpact > 0)
            {
                arrivalImpact = Mathf.Max(0, arrivalImpact - dt * 2.8f);
                if (!animateCamera) { ResetCameraMotion(); return; }
                float kick = Mathf.Sin((1 - arrivalImpact) * Mathf.PI * 4f) * arrivalImpact;
                eye.transform.localPosition = cabinCameraHome + cabinCameraHomeRotation * new Vector3(0, kick * .075f, 0);
                eye.transform.localRotation = cabinCameraHomeRotation * Quaternion.Euler(kick * 1.1f, 0, 0);
                return;
            }
            ResetCameraMotion();
        }

        // Restore the camera's resting pose.
        void ResetCameraMotion()
        {
            if (eye == null || !sceneView.autoFrameCabin) return;
            eye.transform.localPosition = cabinCameraHome;
            eye.transform.localRotation = cabinCameraHomeRotation;
        }

        // Update both control-panel messages.
        void SetControlStatus(string text)
        {
            foreach (var status in controlStatuses) if (status != null) status.text = text;
        }

        // Highlight the selected and current floors.
        void RefreshFloorButtons()
        {
            foreach (var pair in floorButtonVisuals)
            {
                Color color = pair.Key == selectedFloor ? Gold : pair.Key == round.Floor ? Cream : Teal;
                if (pair.Value != null && pair.Value.material != null) pair.Value.material.color = color;
            }
        }

        // Doors close automatically when boarding and passenger transfers are done.
        void AutoDepartAfterTimeout()
        {
            if (phase != Phase.Boarding || MenuManager.TutorialActive && IsNpc) return;
            if (IsNpc) NpcChooseFloor();
            else CloseAndTravel();
        }

        // Holding a direction at a landing means "go": leave as soon as boarding is done.
        float BoardingDurationAtCurrentFloor()
            => !IsNpc && !MenuManager.TutorialActive && SeatControls.Move.magnitude >= .5f
                ? Mathf.Min(AutomaticBoardingSeconds, heldDepartureSeconds) : AutomaticBoardingSeconds;

        // Apply missed-stop penalties, then begin travel.
        void StartMoving()
        {
            if (destination < 0 || destination == round.Floor) return;
            origin = round.Floor;
            int missed = round.LeaveFloor();
            if (missed > 0)
                ShowScorePenalty("MISSED STOP", ElevatorRound.MissedStopPenalty * missed);
            travelDuration = 1.1f + Mathf.Abs(destination - origin) * .8f;
            phase = Phase.Moving; phaseTime = 0;
            SetControlStatus("GOING " + ElevatorRound.FloorNumber(destination));
            notice = missed > 0 ? "You passed someone's floor. Their mood dropped." : "Next stop: " + FloorNames[destination] + ".";
        }

        // Accept floor choices only while stopped or closing.
        void DepartToFloor(int floor)
        {
            if (paused || floor < MinTravelFloor || floor > MaxTravelFloor) return;
            if (floor == round.Floor)
            {
                selectedFloor = -1; destination = -1; RefreshFloorButtons(); SetControlStatus("CURRENT FLOOR");
                return;
            }
            if (phase != Phase.Boarding && phase != Phase.Closing && phase != Phase.Closed) return;
            selectedFloor = floor; destination = floor; RefreshFloorButtons();
            SetControlStatus("GOING " + ElevatorRound.FloorNumber(destination)); Play(click);
            if (phase == Phase.Closed) StartMoving();
            else if (phase == Phase.Boarding)
            {
                CloseRequestedBoardingDoors();
                phase = Phase.Closing;
                phaseTime = 0;
            }
        }

    }
}

// --- from ExtendedElevatorInterior.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    // Optional authored cabin controls used by the Main gameplay scene.
    public sealed partial class ElevatorManager
    {
        [Header("Extended interior")]
        public bool extendedInterior;
        public ElevatorPersonaRig personaPrefab;
        [Range(1, 23)] public int candyStartsAtFloor = ElevatorRound.FloorsPerDimension;
        [Range(1, 23)] public int underwaterStartsAtFloor = ElevatorRound.FloorsPerDimension * 2;
        ElevatorPersonaRig persona;
        GameObject passengerGridObject;
        readonly List<Transform> passengerGridTiles = new List<Transform>();
        readonly List<GameObject> authoredPassengerGridParts = new List<GameObject>();
        float repairProgress;
        float repairedFor;
        int appliedWorld = -1;
        readonly Dictionary<Rider, InteriorTransfer> boardingTransfers = new Dictionary<Rider, InteriorTransfer>();

        sealed class InteriorTransfer
        {
            public Vector3 start, outsideDoor, insideDoor, target, scale, targetScale;
            public Vector3[] path;
            public Quaternion rotation;
            public float time, pathLength;
            public bool gentle;
        }

        void SyncWorldFloorBands()
        {
            candyStartsAtFloor = ElevatorRound.FloorsPerDimension;
            underwaterStartsAtFloor = ElevatorRound.FloorsPerDimension * 2;
        }

        WorldBand BandForFloor(float floor)
        {
            if (floor >= ElevatorRound.FloorsPerDimension * 4) return WorldBand.Space;
            if (floor >= ElevatorRound.FloorsPerDimension * 3) return WorldBand.Forest;
            if (floor >= underwaterStartsAtFloor) return WorldBand.Water;
            if (floor >= candyStartsAtFloor) return WorldBand.Candy;
            return WorldBand.Office;
        }

        // Cabin persona stays gentle in office + candy; only water goes rusty.
        bool FriendlyInterior => BandForFloor(round != null ? round.Floor : 0) != WorldBand.Water;
        bool OfficeInterior => BandForFloor(round != null ? round.Floor : 0) == WorldBand.Office;
        bool PersonaBusy => boardingTransfers.Count > 0 || exiting.Count > 0 || HandymanRepairActive;
        float PersonaExitDuration => FriendlyInterior ? .32f : .3f;

        void InitializeExtendedInterior()
        {
            if (!extendedInterior) return;
            // Hide the entire hardware panel, including its labels and colliders.
            foreach (Transform part in stage.GetComponentsInChildren<Transform>(true))
                if (part.name == "Wall control panel") part.gameObject.SetActive(false);
            foreach (var button in stage.GetComponentsInChildren<ElevatorButton>(true)) button.gameObject.SetActive(false);
            openButtons.Clear(); closeButtons.Clear(); floorButtons.Clear(); floorButtonVisuals.Clear(); controlStatuses.Clear();
            if (!personaPrefab) { Debug.LogError("Assign the interior persona prefab.", this); return; }
            persona = Instantiate(personaPrefab, stage, false);
            persona.name = "Elevator personality";
            InitializeImpairmentIndicators();
            foreach (Transform part in stage.GetComponentsInChildren<Transform>(true))
                if (part.name == "Hall back wall" || part.name == "Hall wall seam") part.gameObject.SetActive(false);
            CacheAuthoredPassengerGrid();
            CreatePassengerGrid();
            ConfigureFloorDisplay();
            UpdateInteriorPersona(0);
        }

        void CacheAuthoredPassengerGrid()
        {
            authoredPassengerGridParts.Clear();
            foreach (Transform part in stage.GetComponentsInChildren<Transform>(true))
            {
                if (part.name.StartsWith("Grid column border")
                    || part.name.StartsWith("Grid row border")
                    || part.name.StartsWith("Grid destination"))
                {
                    authoredPassengerGridParts.Add(part.gameObject);
                    part.gameObject.SetActive(false);
                }
            }
        }

        void SetPassengerGridVisible(bool visible)
        {
            if (passengerGridObject != null) passengerGridObject.SetActive(visible);
        }

        void ConfigureFloorDisplay()
        {
            // Replace the old face with a compact overhead indicator. The
            // frame and inset screen make it read as part of the cabin.
            string initialFloor = ElevatorRound.FloorNumber(round != null ? round.Floor : 0).ToString();
            floorSign.gameObject.SetActive(false);

            if (floorLedPanel == null)
            {
                floorLedPanel = Shape(
                    "Elevator floor LED frame",
                    PrimitiveType.Cube,
                    new Vector3(0f, 2.78f, .33f),
                    new Vector3(1.08f, .42f, .08f),
                    new Color32(43, 48, 78, 255),
                    stage);
                DisableCollider(floorLedPanel);
            }
            if (floorLedScreen == null)
            {
                floorLedScreen = Shape(
                    "Elevator floor LED screen",
                    PrimitiveType.Cube,
                    new Vector3(0f, 2.78f, .39f),
                    new Vector3(.90f, .29f, .035f),
                    new Color32(28, 39, 51, 255),
                    stage);
                DisableCollider(floorLedScreen);
            }

            if (floorLedDigits == null)
            {
                floorLedDigits = new GameObject("Elevator floor LED digits").transform;
                floorLedDigits.SetParent(stage, false);
                floorLedDigits.localPosition = floorLedDigitsHome;

                Vector3[] offsets =
                {
                    new Vector3(0f, LedRowOffset, 0f),
                    new Vector3(LedSideOffset, LedRowOffset * .5f, 0f),
                    new Vector3(LedSideOffset, -LedRowOffset * .5f, 0f),
                    new Vector3(0f, -LedRowOffset, 0f),
                    new Vector3(-LedSideOffset, -LedRowOffset * .5f, 0f),
                    new Vector3(-LedSideOffset, LedRowOffset * .5f, 0f),
                    new Vector3(0f, 0f, 0f)
                };
                for (int digit = 0; digit < floorSegmentRenderers.Length / 7; digit++)
                {
                    for (int segment = 0; segment < 7; segment++)
                    {
                        bool horizontal = segment == 0 || segment == 3 || segment == 6;
                        Vector3 size = horizontal
                            ? new Vector3(LedHorizontalLength, LedSegmentThickness, LedSegmentDepth)
                            : new Vector3(LedSegmentThickness, LedVerticalLength, LedSegmentDepth);
                        Transform part = Shape(
                            "LED digit " + digit + " segment " + segment,
                            PrimitiveType.Cube,
                            offsets[segment],
                            size,
                            floorDisplayColor,
                            floorLedDigits);
                        floorSegmentRenderers[digit * 7 + segment] = part.GetComponent<Renderer>();
                        DisableCollider(part);
                    }
                }
            }

            SetFloorDisplayColor(floorDisplayColor);
            SetFloorDisplayText(initialFloor);
        }

        void SetFloorDisplayText(string value)
        {
            if (floorSign != null) floorSign.text = value;
            if (floorLedDigits == null) return;

            string display = string.IsNullOrEmpty(value) ? "1" : value;
            int maxDigits = floorSegmentRenderers.Length / 7;
            int digitCount = Mathf.Clamp(display.Length, 1, maxDigits);
            float firstX = -(digitCount - 1) * LedDigitPitch * .5f;
            for (int digit = 0; digit < maxDigits; digit++)
            {
                bool validDigit = digit < digitCount && display[digit] >= '0' && display[digit] <= '9';
                int digitValue = validDigit ? display[digit] - '0' : 0;
                for (int segment = 0; segment < 7; segment++)
                {
                    Renderer led = floorSegmentRenderers[digit * 7 + segment];
                    if (led == null) continue;
                    float segmentX = segment == 1 || segment == 2
                        ? LedSideOffset
                        : segment == 4 || segment == 5 ? -LedSideOffset : 0f;
                    float displayX = firstX + digit * LedDigitPitch + segmentX;
                    led.transform.localPosition = new Vector3(
                        -displayX,
                        led.transform.localPosition.y,
                        led.transform.localPosition.z);
                    bool lit = validDigit && SevenSegmentDigits[digitValue][segment];
                    led.enabled = validDigit;
                    if (validDigit) led.sharedMaterial = Mat(lit ? floorDisplayColor : LedInactive);
                }
            }
        }

        void SetFloorDisplayColor(Color color)
        {
            floorDisplayColor = color;
            if (floorSign != null) floorSign.color = color;
            SetFloorDisplayText(floorSign != null ? floorSign.text : "1");
        }

        void DisableCollider(Transform part)
        {
            Collider collider = part ? part.GetComponent<Collider>() : null;
            if (collider) collider.enabled = false;
        }


        void CreatePassengerGrid()
        {
            if (passengerGridObject != null) return;

            passengerGridTiles.Clear();

            passengerGridObject = new GameObject("Passenger 3x3 floor grid");
            passengerGridObject.transform.SetParent(stage, false);
            passengerGridObject.transform.localPosition = Vector3.zero;
            passengerGridObject.transform.localRotation = Quaternion.identity;

            float[] xBoundaries = CabinTileXBounds;
            float[] zBoundaries = CabinTileZBounds;
            Color tileGray = new Color32(82, 96, 116, 210);

            // Touching floor tiles cover the cabin-floor seams inside each cell.
            for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
            {
                Vector3 center = new Vector3(
                    (xBoundaries[column] + xBoundaries[column + 1]) * .5f,
                    .085f,
                    (zBoundaries[row] + zBoundaries[row + 1]) * .5f);
                Vector3 size = new Vector3(
                    xBoundaries[column + 1] - xBoundaries[column],
                    .012f,
                    zBoundaries[row + 1] - zBoundaries[row]);
                Transform tile = Shape("Grid tile " + row + " " + column,
                    PrimitiveType.Cube, center, size, tileGray, passengerGridObject.transform);
                passengerGridTiles.Add(tile);
                Renderer tileRenderer = tile.GetComponent<Renderer>();
                if (tileRenderer != null)
                {
                    tileRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    tileRenderer.receiveShadows = false;
                }
                DisableCollider(tile);
            }

            // Mark only the four boundaries between the nine placement cells.
            // Keep these above the colored tiles so each cell stays clear inside.
            Color dividerGray = new Color32(207, 210, 211, 255);
            for (int i = 1; i < 3; i++)
            {
                CreatePassengerGridDivider("Grid column " + i,
                    new Vector3(xBoundaries[i], .099f, (zBoundaries[0] + zBoundaries[3]) * .5f),
                    new Vector3(.035f, .012f, zBoundaries[3] - zBoundaries[0]), dividerGray);
                CreatePassengerGridDivider("Grid row " + i,
                    new Vector3((xBoundaries[0] + xBoundaries[3]) * .5f, .099f, zBoundaries[i]),
                    new Vector3(xBoundaries[3] - xBoundaries[0], .012f, .035f), dividerGray);
            }

            passengerGridObject.SetActive(false);
        }

        void CreatePassengerGridDivider(string name, Vector3 center, Vector3 size, Color color)
        {
            Transform divider = Shape(name, PrimitiveType.Cube, center, size, color, passengerGridObject.transform);
            Renderer renderer = divider.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            DisableCollider(divider);
        }

        void UpdateInteriorPersona(float dt)
        {
            if (!extendedInterior || !persona) return;
            bool showGrid = phase == Phase.Boarding && (selectedRider != null || draggedRider != null);
            SetPassengerGridVisible(showGrid);
            if (showGrid && draggedRider == null)
            {
                if (selectedRider != null && !selectedRider.Boarded
                    && round.HasCapacityFor(selectedRider)
                    && TryCabinTilePlacement(selectedRider,
                        new Vector3(0f, .12f, CabinTileZ[0]), false, out Vector3 preview))
                    SetPassengerGridPreview(selectedRider, preview, true);
                else SetPassengerGridPreview(null, Vector3.zero, false);
            }
            repairedFor = Mathf.Max(0, repairedFor - dt);
            WorldBand band = BandForFloor(round.Floor);
            persona.SetWorld(band, repairedFor > 0 || HasHandyman);
            UpdateImpairmentIndicators();
            SetFloorDisplayColor(MenuPresentation.Paper);
            int world = (int)band;
            if (appliedWorld != world)
            {
                appliedWorld = world;
                var tint = new MaterialPropertyBlock();
                Material finish = Resources.Load<Material>("TransitFinishes/" + band + "Floor");
                Color wall = CabinEnamel(band);
                Color floorTint = finish != null ? finish.color : MenuPresentation.Wall;
                Color ceilingTint = Color.Lerp(wall, MenuPresentation.Paper, .45f);
                Color fittings = Color.Lerp(MenuPresentation.Brass, wall, .32f);
                foreach (var surface in stage.GetComponentsInChildren<Renderer>(true))
                {
                    string part = surface.name;
                    if (part == "Cabin floor" && finish != null)
                    {
                        surface.sharedMaterial = finish;
                        continue;
                    }
                    Color color = wall;
                    if (part == "Cabin floor" || part == "Hall floor"
                        || part.StartsWith("Floor seam") || part.StartsWith("Hall tile")) color = floorTint;
                    else if (part.StartsWith("Handrail") || part.StartsWith("Threshold")
                        || part.StartsWith("Back metal")) color = fittings;
                    else if (part == "Hall ceiling" || part == "Hall upper band"
                        || part.StartsWith("Ceiling")) color = ceilingTint;
                    else if (part != "Right wall" && part != "Left wall" && !part.StartsWith("Sliding door")
                        && part != "Back wall") continue;
                    if (part.StartsWith("Sliding door")) color.a = .5f;
                    surface.GetPropertyBlock(tint);
                    tint.SetColor("_BaseColor", color); tint.SetColor("_Color", color);
                    surface.SetPropertyBlock(tint);
                }
                Color lamp = band == WorldBand.Office ? new Color(1f, .96f, .88f)
                    : band == WorldBand.Candy ? new Color(1f, .88f, .94f)
                    : new Color(.45f, .82f, .95f);
                foreach (var lampLight in sceneView.lights ?? System.Array.Empty<Light>())
                {
                    if (!lampLight) continue;
                    lampLight.color = lamp;
                    lampLight.intensity = band == WorldBand.Water ? 0.85f
                        : band == WorldBand.Candy ? 1.15f : 1.05f;
                }
            }
            persona.Tick(dt, phase == Phase.Moving, PersonaBusy);
        }

        static Color CabinEnamel(WorldBand band)
        {
            switch (band)
            {
                case WorldBand.Candy: return new Color32(243, 194, 192, 255);
                case WorldBand.Water: return new Color32(100, 155, 151, 255);
                case WorldBand.Forest: return new Color32(152, 159, 112, 255);
                case WorldBand.Space: return new Color32(142, 138, 181, 255);
                default: return new Color32(230, 213, 184, 255);
            }
        }

        void HandleInteriorController(float dt)
        {
            InputManager.SeatInput input = SeatControls;
            Mouse mouse = MenuManager.TutorialActive ? null : Mouse.current;
            Vector2 mouseGui = mouse == null ? Vector2.zero
                : new Vector2(mouse.position.ReadValue().x, Screen.height - mouse.position.ReadValue().y);
            if (Match != null)
            {
                Rect view = Match.ViewRect(Seat);
                mouseGui.x -= view.x;
                mouseGui.y -= view.y;
            }
            GetMouseControlRects(out var mouseUp, out var mouseDown, out _,
                out _, out var mouseKickout, out var mouseRepair);
            if (phase == Phase.Moving)
            {
                float horizontal = input.Move.x;
                float vertical = input.Move.y;
                bool mouseUpHeld = mouse != null && mouse.leftButton.isPressed && mouseUp.Contains(mouseGui);
                bool mouseDownHeld = mouse != null && mouse.leftButton.isPressed && mouseDown.Contains(mouseGui);
                if (mouseUpHeld || mouseDownHeld) vertical = mouseUpHeld ? 1 : -1;
                bool boost = input.BoostHeld || mouseUpHeld || mouseDownHeld;
                // A/D queues a turn onto the next floor rail; W/S onto the next track.
                ReadRouteInput(horizontal, vertical, boost);
                SetTravelInput(OnFloorRail ? 0f : vertical, boost);
                return;
            }
            if (phase != Phase.Boarding) return;
            if (input.KickoutPressed) { KickoutSelectedPublic(); return; }
            if (HasSelectedBoardedPassenger && mouse != null
                && mouse.leftButton.wasPressedThisFrame && mouseKickout.Contains(mouseGui))
            { KickoutSelectedPublic(); return; }
            bool repair = input.RepairHeld
                || mouse != null && mouse.leftButton.isPressed && mouseRepair.Contains(mouseGui);
            if (!FriendlyInterior && repairedFor <= 0 && repair)
            {
                repairProgress += dt;
                notice = "Repairing rusty mechanism... " + Mathf.RoundToInt(repairProgress / 2f * 100) + "%";
                if (repairProgress >= 2f)
                {
                    repairedFor = 20f; repairProgress = 0; rustExposure = 0; Play(ding);
                    notice = "Gears patched. A handyman onboard restores full performance.";
                }
            }
            else repairProgress = 0;
        }

        void BoardPassengerWithPersona(Rider rider)
        {
            if (!boardingDoorOpen || !CanBoardAutomatically(rider)
                || !figures.TryGetValue(rider, out var figure)) return;
            if (!round.HasCapacityFor(rider))
            {
                int available = Mathf.Max(0, ElevatorRound.Capacity - round.Load);
                string unit = rider.Space == 1 ? " space" : " spaces";
                SetControlStatus("OVERLOADED");
                notice = "ELEVATOR OVERLOADED! " + rider.Name + " needs " + rider.Space + unit + "; only " + available + " left.";
                ShowActionFeedback("NO ROOM!", false);
                Play(buzz);
                return;
            }
            if (TryCabinTilePlacement(rider, new Vector3(0f, .12f, CabinTileZ[0]), false, out Vector3 spot))
            {
                if (!round.Board(rider)) return;
                ShowActionFeedback("ON BOARD!", true);
                Match?.NotifyPassengerBoarded(this, rider);
                AdoptWaitingFigure(rider);
                PlayPassengerBoardingVoice(rider);
                cabinPositions[rider] = spot;
                RememberCabinTileRun(rider, spot);
                BeginPersonaBoard(rider, figure.localPosition, spot);
                IntroduceBoardedPassenger(rider);
                Match?.PassengerBoarded(this, rider);
                notice = FriendlyInterior ? "Come on in. I'll give you a hand!" : "In you go! Cough... salt water in my gears again.";
                return;
            }
            SetControlStatus("NO OPEN TILES");
            notice = rider.Name + " needs " + rider.Space + " adjacent open tile"
                + (rider.Space == 1 ? "." : "s.") + " Rearrange or unload someone first.";
            ShowActionFeedback("NO OPEN TILES!", false);
            Play(buzz);
        }

        void BeginPersonaBoard(Rider rider, Vector3 start, Vector3 target)
        {
            if (!extendedInterior || !figures.TryGetValue(rider, out var figure)) return;
            Vector3 doorway = FrontDoorThreshold();
            float clearance = PartyRadius(rider) + .22f;
            var transfer = new InteriorTransfer
            {
                start = start, outsideDoor = doorway + Vector3.back * clearance,
                insideDoor = doorway + Vector3.forward * clearance, target = target,
                scale = figure.localScale, targetScale = figure.localScale,
                rotation = figure.localRotation, gentle = FriendlyInterior
            };
            transfer.path = new[] { start, transfer.outsideDoor, transfer.insideDoor, target };
            for (int point = 1; point < transfer.path.Length; point++)
                transfer.pathLength += Vector3.Distance(transfer.path[point - 1], transfer.path[point]);
            boardingTransfers[rider] = transfer;
            figure.localPosition = start;
            BeginHandymanRepair(rider);
            Play(FriendlyInterior ? chime : buzz);
        }

        bool AnimatePersonaBoard(Rider rider, Transform figure, float dt)
        {
            if (!boardingTransfers.TryGetValue(rider, out var transfer)) return false;
            transfer.time += dt / PassengerBoardingSeconds;
            // Preserve the personality hop, but carry it along the front
            // doorway's approach and crossing instead of cutting through a wall.
            ElevatorPersonaRig.PassengerPose(Vector3.zero, Vector3.forward, transfer.time, transfer.gentle,
                out Vector3 pose, out float lean, out float squash);
            Vector3 position = BoardingPathPosition(transfer, pose.z) + Vector3.up * pose.y;
            figure.localPosition = position;
            // Mina must keep facing the camera while being carried inside so
            // the baby never turns into an unreadable swaddle silhouette.
            float facing = rider.HasFeature(PassengerFeature.CryingBaby) ? 180f : 0f;
            figure.localRotation = Quaternion.Euler(lean, facing, 0);
            Vector3 baseScale = Vector3.Lerp(transfer.scale, transfer.targetScale,
                Mathf.SmoothStep(0, 1, Mathf.Clamp01(transfer.time)));
            figure.localScale = Vector3.Scale(baseScale,
                new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash)));
            if (persona) persona.GuidePassenger(position, transfer.time, transfer.gentle, true);
            if (transfer.time >= 1)
            {
                figure.localPosition = transfer.target; figure.localScale = transfer.targetScale;
                figure.localRotation = Quaternion.Euler(0, facing, 0);
                boardingTransfers.Remove(rider);
                if (persona) persona.RestHands();
            }
            return true;
        }

        static Vector3 BoardingPathPosition(InteriorTransfer transfer, float progress)
        {
            float distance = progress * transfer.pathLength;
            for (int point = 1; point < transfer.path.Length; point++)
            {
                Vector3 start = transfer.path[point - 1], end = transfer.path[point];
                float length = Vector3.Distance(start, end);
                if (length <= .001f) continue;
                if (distance < 0f) return start + (end - start).normalized * distance;
                if (distance <= length) return Vector3.Lerp(start, end, distance / length);
                distance -= length;
            }
            return transfer.target;
        }

        void ClearInteriorTransfers()
        {
            foreach (var item in boardingTransfers)
                if (figures.TryGetValue(item.Key, out var figure))
                    figure.localScale = item.Key.Boarded ? item.Value.targetScale : item.Value.scale;
            boardingTransfers.Clear();
            repairProgress = repairedFor = 0;
            if (persona) persona.RestHands();
        }

        void DrawInteriorHUD()
        {
            if (!extendedInterior) return;
            float hudScale = Mathf.Max(1, Screen.height / 900f);
            float screenHeight = Screen.height / hudScale;
            float width = Mathf.Min(680, Screen.width / hudScale - 24);
            if (!compactTopHud && DisplayBuildingView)
            {
                Panel(new Rect(12, 42, 550, 153), new Color(Ink.r, Ink.g, Ink.b, .92f));
                string status = phase == Phase.Opening ? "DOORS OPENING" : phase == Phase.Docking ? "DOCKING AT FLOOR " + ElevatorRound.FloorNumber(destination)
                    : OnFloorRail ? (Mathf.Abs(railVelocity) < .05f ? "STOPPED" : railVelocity >= 0 ? "GOING RIGHT" : "GOING LEFT") + "  /  FLOOR " + ElevatorRound.FloorNumber(railFloor)
                    : Mathf.Abs(travelVelocity) < .05f ? "STOPPED  /  FLOOR " + ElevatorRound.FloorNumber(NearbyFloor)
                    : (travelVelocity >= 0 ? "GOING UP" : "GOING DOWN") + "  /  " + (travelFloor % ElevatorRound.FloorsPerDimension + 1f).ToString("0.0");
                Label(new Rect(24, 49, 500, 30), status, large);
                string moveHint = phase == Phase.Moving
                    ? "Hold " + GameplayVerticalKeys + " to move · release to brake"
                    : "Hold " + GameplayVerticalKeys + " to move";
                Label(new Rect(24, 84, 500, 28), moveHint, body);
                Label(new Rect(24, 112, 500, 24), WorldName(travelFloor), small);
                bool accelerating = OnFloorRail ? railBoost : boostHeld && boostAxis != 0;
                string movement = RouteSpeed < .05f ? "STOPPED" : accelerating ? "BOOSTING" : "MOVING";
                Label(new Rect(24, 137, 525, 24), RouteSpeed.ToString("0.00") + " floors/s  |  " + movement, body);
                Label(new Rect(24, 164, 525, 24), ImpairmentDescription, small);
            }
            else if (!compactTopHud)
            {
                Panel(new Rect(12, 42, Mathf.Min(width, 500), 97), new Color(Ink.r, Ink.g, Ink.b, .88f));
                Label(new Rect(24, 49, 444, 25), WorldStatusLine(round.Floor), body);
                Label(new Rect(24, 77, 444, 24), "FLOOR " + ElevatorRound.FloorNumber(round.Floor) + "  |  Open multiple doors", small);
                Label(new Rect(24, 106, 476, 24), ImpairmentDescription, small);
            }
            AngularPanel(new Rect(12, screenHeight - 54, width, 42),
                WorldAccent(DisplayBuildingView ? travelFloor : round.Floor));
            string prompt;
            string footerKey;
            if (DisplayBuildingView)
            {
                prompt = Match != null
                    ? "HOLD " + GameplayVerticalKeys + " TO MOVE   ·   " + GameplayHorizontalKeys + " SWITCH TRACK"
                    : "HOLD DIRECTION TO MOVE   ·   RELEASE TO BRAKE";
                footerKey = null;
            }
            else if (selectedRider == null)
            {
                prompt = "DOORS AUTO-OPEN, BOARD, AND CLOSE";
                footerKey = null;
            }
            else
            {
                prompt = selectedRider.Name + " → F" + DestinationTag(selectedRider)
                    + (selectedRider.Boarded ? "   ·   KICK OUT" : "   ·   AUTO BOARD");
                if (GameplayUsesKeyboard)
                    prompt += selectedRider.Boarded ? "   ·   DRAG OUT" : "   ·   DRAG IN";
                footerKey = selectedRider.Boarded ? GameplayKickoutKey : null;
            }
            DrawGameplayKeyHint(new Rect(24, screenHeight - 53, 42, 42), footerKey);
            float promptX = footerKey != null ? 76 : 24;
            Label(new Rect(promptX, screenHeight - 48, width - promptX, 30),
                DisplayBuildingView ? WorldName(travelFloor) + "   ·   " + prompt : prompt, body);
        }
    }
}

// --- from UnderwaterImpairment.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    public sealed partial class ElevatorManager
    {
        [Header("Rust and handyman")]
        public StarfishImpairmentView impairmentGaugePrefab;
        [Min(1)] public float secondsPerRustLevel = 25f;
        [Range(.1f, .9f)] public float underwaterSpeedMultiplier = .58f;
        [Range(.1f, .9f)] public float underwaterAccelerationMultiplier = .45f;
        [Header("Passenger speed effects")]
        [Range(1f, 2f)] public float clownSpeedMultiplier = 2f;
        [Range(.25f, 1f)] public float grandmaSpeedMultiplier = .5f;
        [Range(.7f, 1f)] public float extraGrandmaSpeedMultiplier = .85f;
        [Range(.2f, .5f)] public float minimumGrandmaSpeedMultiplier = .3f;
        float rustExposure;
        float underwaterFloodTime;
        float underwaterFloodLevel;
        int observedRustStage;
        StarfishImpairmentView interiorImpairment, exteriorImpairment;
        float MovementFloor => BuildingView ? travelFloor : round.Floor;
        bool InWater => BandForFloor(MovementFloor) == WorldBand.Water;
        bool HasHandyman
        {
            get
            {
                if (round == null) return false;
                foreach (var rider in round.Riders)
                    if (rider.HasFeature(PassengerFeature.ClearsRust) && round.Owns(rider)) return true;
                return false;
            }
        }
        int ImpairmentLevel => !InWater || HasHandyman ? 0 : 1 + Mathf.Clamp(Mathf.FloorToInt(rustExposure / secondsPerRustLevel), 0, 2);
        // A hit slows the car, then speed eases back over the last part of the slow
        // instead of snapping, so recovery feels like regaining grip.
        float CollisionMultiplier => collisionSlowTimer > 0
            ? Mathf.Lerp(1f, .45f, Mathf.Clamp01(collisionSlowTimer / .8f)) : 1f;
        float PassengerSpeedMultiplier
        {
            get
            {
                GetPassengerSpeedEffects(out bool clownBoost, out int grandmaCount);
                // Keep the first slowdown, then stack smaller penalties without stopping the car.
                float grandmaMultiplier = grandmaCount == 0 ? 1f
                    : Mathf.Max(minimumGrandmaSpeedMultiplier,
                        grandmaSpeedMultiplier * Mathf.Pow(extraGrandmaSpeedMultiplier, grandmaCount - 1));
                return (clownBoost ? clownSpeedMultiplier : 1f)
                    * grandmaMultiplier;
            }
        }
        void GetPassengerSpeedEffects(out bool clownBoost, out int grandmaCount)
        {
            clownBoost = false;
            grandmaCount = 0;
            if (round == null) return;
            foreach (var rider in round.Riders)
            {
                if (!round.Owns(rider)) continue;
                clownBoost |= rider.HasFeature(PassengerFeature.SpeedBoost);
                if (rider.HasFeature(PassengerFeature.SpeedSlow)) grandmaCount++;
            }
        }
        string PassengerSpeedStatus
        {
            get
            {
                GetPassengerSpeedEffects(out bool clownBoost, out int grandmaCount);
                if (!clownBoost && grandmaCount == 0) return string.Empty;
                string grandmaLabel = grandmaCount > 1 ? "GRANDMA x" + grandmaCount : "GRANDMA";
                string passenger = clownBoost && grandmaCount > 0 ? "CLOWN + " + grandmaLabel
                    : clownBoost ? "CLOWN BOOST" : grandmaLabel + " SLOW";
                return passenger + " · SPEED x" + PassengerSpeedMultiplier.ToString("0.00");
            }
        }
        float SpeedMultiplier => (ImpairmentLevel == 0 ? 1 : underwaterSpeedMultiplier * Mathf.Lerp(1, .55f, (ImpairmentLevel - 1) * .5f))
            * CollisionMultiplier * PassengerSpeedMultiplier * WorldHazardSpeedMultiplier;
        float AccelerationMultiplier => (ImpairmentLevel == 0 ? 1 : underwaterAccelerationMultiplier * Mathf.Lerp(1, .5f, (ImpairmentLevel - 1) * .5f))
            * CollisionMultiplier * PassengerSpeedMultiplier * WorldHazardSpeedMultiplier;
        float WorldCruiseSpeed => BandForFloor(MovementFloor) == WorldBand.Candy ? candyFloorsPerSecond
            : BandForFloor(MovementFloor) == WorldBand.Water ? underwaterFloorsPerSecond : floorsPerSecond;
        float CruiseSpeed => WorldCruiseSpeed * SpeedMultiplier;
        float CurrentAcceleration => boostAcceleration * AccelerationMultiplier;
        float SpeedLimit => maximumTravelSpeed * SpeedMultiplier;

        // Rust and other impairments make acceleration sluggish relative to top speed.
        float ImpairedAccelerationScale => Mathf.Clamp01(AccelerationMultiplier / Mathf.Max(.01f, SpeedMultiplier));

        // Snappy launch from rest, a quick turnaround when reversing, and a gentle
        // settle back to cruise after a boost.
        float EaseTowardCruise(float velocity, int direction, float dt)
        {
            float cruise = CruiseSpeed;
            float acceleration;
            if (velocity * direction < -.01f)
                acceleration = Mathf.Max(CurrentAcceleration * 1.8f, cruise / Mathf.Max(.02f, turnaroundSeconds));
            else if (velocity * direction > cruise)
                acceleration = CurrentAcceleration * 1.6f;
            else
                acceleration = Mathf.Max(CurrentAcceleration * .7f,
                    cruise / Mathf.Max(.02f, launchSeconds) * ImpairedAccelerationScale);
            return Mathf.MoveTowards(velocity, direction * cruise, acceleration * dt);
        }

        float EaseTowardStop(float velocity, float dt)
        {
            float braking = Mathf.Max(CurrentAcceleration * 1.8f, CruiseSpeed / Mathf.Max(.02f, brakeSeconds));
            return Mathf.MoveTowards(velocity, 0f, braking * dt);
        }

        // Boost pushes hard; from rest or while reversing it first uses the snappy launch.
        float ApplyBoost(float velocity, int direction, float dt)
        {
            if (velocity * direction < CruiseSpeed) velocity = EaseTowardCruise(velocity, direction, dt);
            return Mathf.Clamp(velocity + direction * CurrentAcceleration * boostAccelerationScale * dt,
                -SpeedLimit, SpeedLimit);
        }

        [Header("Passenger data")]
        public PassengerCatalog passengerCatalog;

        ElevatorRound CreateExtendedRound()
        {
            var result = passengerCatalog != null && passengerCatalog.types != null && passengerCatalog.types.Length > 0
                ? ElevatorRound.FromCatalog(passengerCatalog)
                : new ElevatorRound();
            result.LateDeliveriesScore = !zeroScoreWhenMad;
            for (int floor = underwaterStartsAtFloor;
                floor < underwaterStartsAtFloor + ElevatorRound.FloorsPerDimension; floor++)
            {
                int first = result.Riders.FindIndex(rider => rider.Origin == floor);
                PassengerData handyman = passengerCatalog != null ? passengerCatalog.FindKind("HANDYMAN") : null;
                int destination = ElevatorRound.DestinationFor("HANDYMAN", floor);
                Rider fixer = handyman != null
                    ? handyman.CreateRider(floor, destination)
                    : new Rider
                    {
                        Name = "Casey", Kind = "HANDYMAN", Badge = "FIX", Color = 4,
                        Request = "Rust-free while I'm aboard!", Origin = floor, Destination = destination,
                        Space = 1, Patience = 80, Remaining = 80, Bonus = 110
                    };
                result.Riders.Insert(first < 0 ? result.Riders.Count : Mathf.Min(first + 2, result.Riders.Count), fixer);
            }
            ExpandProgressionRoster(result);
            result.ConfigureDimension(GameManager.Instance != null ? GameManager.Instance.ActiveDimension : 0);
            result.CenterStopsOnly = MenuManager.TutorialActive;
            result.AssignStops();
            result.AssignBoardingDoors();
            float patienceScale = Mathf.Max(1f, patienceDurationMultiplier);
            foreach (var rider in result.Riders)
            {
                rider.Patience *= patienceScale;
                rider.Remaining = rider.Patience;
            }
            return result;
        }

        // Keep five potential parties at every floor. The round rules reveal
        // only 2, 3, 4, then 5 of them as the shift becomes more demanding.
        // Duplicate only regular passengers so unique mechanic counts stay stable.
        void ExpandProgressionRoster(ElevatorRound targetRound)
        {
            for (int floor = 0; floor < ElevatorRound.Floors; floor++)
            {
                var floorRiders = targetRound.Riders.FindAll(rider => rider.Origin == floor);
                if (floorRiders.Count == 0) continue;
                string repeatKind = floor < candyStartsAtFloor ? "INTERVIEW"
                    : floor < underwaterStartsAtFloor ? "PREGNANT" : (floor % 2 == 0 ? "HANDYMAN" : "DIVER");
                Rider template = floorRiders.Find(rider => rider.Kind == repeatKind)
                    ?? floorRiders.Find(rider => rider.Kind != "BOSS"
                        && rider.Kind != "HANDYMAN" && rider.Kind != "GROUP")
                    ?? floorRiders[0];
                while (floorRiders.Count < 5)
                {
                    int destination = ElevatorRound.DestinationFor(template.Kind, floor);
                    Rider copy = template.Data != null
                        ? template.Data.CreateRider(floor, destination)
                        : new Rider
                        {
                            Data = template.Data,
                            Name = template.Name,
                            Request = template.Request,
                            Kind = template.Kind,
                            Badge = template.Badge,
                            Color = template.Color,
                            Origin = floor,
                            Destination = destination,
                            Space = template.Space,
                            Patience = template.Patience,
                            Remaining = template.Patience,
                            Arrival = template.Kind == "ELDERLY"
                                ? ElevatorRound.ElderlyArrivalSeconds : template.Arrival,
                            Bonus = template.Bonus
                        };
                    targetRound.Riders.Add(copy);
                    floorRiders.Add(copy);
                }
            }
        }

        void InitializeImpairmentIndicators()
        {
            if (!impairmentGaugePrefab) { Debug.LogError("Assign the gear impairment gauge.", this); return; }
            interiorImpairment = Instantiate(impairmentGaugePrefab, stage, false);
            interiorImpairment.name = "Interior gear rust meter";
            interiorImpairment.transform.localPosition = new Vector3(0, 3.31f, .48f);
            interiorImpairment.transform.localScale = Vector3.one * .85f;
            exteriorImpairment = Instantiate(impairmentGaugePrefab, exteriorCar, false);
            exteriorImpairment.name = "Exterior gear rust meter";
            exteriorImpairment.transform.localPosition = new Vector3(0, 1.65f, -1.05f);
            exteriorImpairment.transform.localRotation = Quaternion.Euler(0, 180, 0);
            exteriorImpairment.transform.localScale = Vector3.one * 1.8f;
            foreach (Transform part in exteriorImpairment.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = ExteriorLayer;
        }

        void AccumulateRust(float dt)
        {
            if (!InWater) rustExposure = Mathf.Max(0, rustExposure - dt * 2);
            else if (!HasHandyman && repairedFor <= 0) rustExposure = Mathf.Min(secondsPerRustLevel * 2, rustExposure + dt);

            int currentStage = Mathf.FloorToInt(rustExposure / secondsPerRustLevel);
            if (currentStage > observedRustStage && InWater && !HasHandyman)
                ShowUnderwaterFlood();
            observedRustStage = currentStage;
        }

        void ShowUnderwaterFlood()
        {
            if (InWater) underwaterFloodTime = 2.6f;
        }
        void UpdateImpairmentIndicators()
        {
            // Keep both views synchronized with the current gear damage.
            int severity = HandymanRepairPending ? repairGearLevel : ImpairmentLevel;
            bool showGears = InWater;
            if (interiorImpairment)
            {
                interiorImpairment.SetSeverity(severity);
                interiorImpairment.gameObject.SetActive(showGears);
            }
            if (exteriorImpairment)
            {
                exteriorImpairment.SetSeverity(severity);
                exteriorImpairment.gameObject.SetActive(showGears);
            }
        }
        string ImpairmentDescription
        {
            get
            {
                string impairment = HasHandyman ? "HANDYMAN ABOARD - no rust slowdown"
                    : ImpairmentLevel == 0 ? "NO IMPAIRMENT"
                    : "RUST " + ImpairmentLevel + "/3 - " + (ImpairmentLevel == 1 ? "sluggish" : ImpairmentLevel == 2 ? "worn gears" : "severely impaired");
                string passengerSpeed = PassengerSpeedStatus;
                return string.IsNullOrEmpty(passengerSpeed) ? impairment : passengerSpeed + "  |  " + impairment;
            }
        }
    }
}

// --- from TravelView.cs ---
namespace CrazyElevator.Managers
{
    public sealed partial class ElevatorManager
    {
        const int ExteriorLayer = 31;
        // Keep in sync with the authored landings in ExteriorWorld.prefab.
        public const float ShaftFloorHeight = 13.2f;
        [Header("Shaft view")]
        [UnityEngine.Serialization.FormerlySerializedAs("showCabinPreview")]
        public bool showPassengerList = true;
        [UnityEngine.Serialization.FormerlySerializedAs("cabinPreviewWidth")]
        [Range(.2f, .45f)] public float passengerListWidth = .3f;
        [Range(0, .04f)] public float cabinTravelShake = .022f;
        [Range(0, .25f)] public float shaftTravelShake = .1f;
        Camera exteriorCamera;
        Transform exteriorCar;
        Quaternion exteriorCarHomeRotation;
        Vector2 exteriorCollisionHalfSize = new Vector2(1.325f, 1.325f);
        Vector3 exteriorCollisionCenterOffset;
        bool showingTravelView;
        const float CameraSwitchSeconds = .55f;
        float cameraViewBlend;
        bool cameraViewReady;

        // The static cabin shell defines contact size. Animated doors, riders,
        // labels, and the hidden legacy car must not enlarge collision bounds.
        void CacheExteriorCollisionSize()
        {
            if (exteriorCar == null || stage == null) return;
            Renderer[] renderers = stage.GetComponentsInChildren<Renderer>(true);
            bool found = false;
            Bounds bounds = default;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                    || renderer.name != "Back wall" && renderer.name != "Cabin floor") continue;
                if (!found) { bounds = renderer.bounds; found = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            // Replacement cabin art may use other names; still ignore hidden parts.
            if (!found)
                foreach (Renderer renderer in renderers)
                {
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    if (!found) { bounds = renderer.bounds; found = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
            if (!found) return;
            exteriorCollisionHalfSize = new Vector2(
                Mathf.Max(.1f, bounds.extents.x), Mathf.Max(.1f, bounds.extents.y));
            exteriorCollisionCenterOffset = exteriorCar.InverseTransformPoint(bounds.center);
        }

        public Vector2 ExteriorCollisionHalfSize => exteriorCollisionHalfSize;

        public Vector3 ShaftWorldPosition
        {
            get
            {
                if (exteriorCar != null) return exteriorCar.position;
                float x = Match != null ? Match.ShaftX(this) : ElevatorMatchType.ShaftCenterX;
                Vector3 local = new Vector3(x, CurrentFloor * ShaftFloorHeight + 1.4f, -.8f);
                return exteriorCar != null && exteriorCar.parent != null
                    ? exteriorCar.parent.TransformPoint(local) : local;
            }
        }
        string WorldName(float floor)
        {
            switch (BandForFloor(floor))
            {
                case WorldBand.Office: return "OFFICE";
                case WorldBand.Candy: return "CANDY";
                case WorldBand.Water: return "UNDERWATER";
                case WorldBand.Forest: return "MYSTICAL FOREST";
                default: return "SPACE";
            }
        }

        string WorldStatusLine(float floor)
        {
            switch (BandForFloor(floor))
            {
                case WorldBand.Office: return "OFFICE  /  floors 1-" + ElevatorRound.PlayableFloorsPerDimension;
                case WorldBand.Candy: return "CANDY  /  floors 1-" + ElevatorRound.PlayableFloorsPerDimension;
                case WorldBand.Water: return "UNDERWATER  /  " + (HasHandyman ? "handyman on duty" : repairedFor > 0 ? "patched up" : "rusty & needs repair");
                case WorldBand.Forest: return "MYSTICAL FOREST  /  floors 1-" + ElevatorRound.PlayableFloorsPerDimension;
                default: return "SPACE  /  floors 1-" + ElevatorRound.PlayableFloorsPerDimension;
            }
        }

        Color WorldAccent(float floor)
        {
            switch (BandForFloor(floor))
            {
                case WorldBand.Office: return new Color32(98, 132, 178, 255);
                case WorldBand.Candy: return new Color32(236, 118, 188, 255);
                case WorldBand.Water: return new Color32(48, 196, 210, 255);
                case WorldBand.Forest: return new Color32(145, 204, 144, 255);
                default: return new Color32(174, 143, 242, 255);
            }
        }

        Color WorldSky(float floor)
        {
            if (floor >= ElevatorRound.FloorsPerDimension * 4) return new Color32(34, 20, 73, 255);
            if (floor >= ElevatorRound.FloorsPerDimension * 3) return new Color32(40, 38, 79, 255);
            // Soft blend near band edges so travel reads as climbing through layers.
            float candy = candyStartsAtFloor;
            float water = underwaterStartsAtFloor;
            Color office = new Color32(176, 198, 224, 255);
            // Candy / water skies match the FBX backdrop sky planes (WorldArtMaterials).
            Color candySky = new Color32(196, 172, 246, 255);
            Color waterSky = new Color32(30, 96, 146, 255);
            if (floor < candy - 0.5f) return office;
            if (floor < candy + 0.5f)
                return Color.Lerp(office, candySky, Mathf.InverseLerp(candy - 0.5f, candy + 0.5f, floor));
            if (floor < water - 0.5f) return candySky;
            if (floor < water + 0.5f)
                return Color.Lerp(candySky, waterSky, Mathf.InverseLerp(water - 0.5f, water + 0.5f, floor));
            return waterSky;
        }

        // The cabin closes first. The building stays visible until docking and door opening finish.
        void LateUpdate()
        {
            if (!exteriorCamera || round == null || !eye) return;
            if (!MenuManager.TutorialActive) tutorialPassengerView = false;
            showingTravelView = DisplayBuildingView;
            bool cameraPaused = paused || MenuManager.IsOpen || Time.timeScale <= 0f || dimensionRevealActive
                || GameManager.Instance != null && GameManager.Instance.IsAbilityIntroActor(this)
                || Match != null && (Match.Paused || Match.DimensionRevealActive);
            float dt = cameraPaused ? 0f : Time.deltaTime;
            UpdateHudScore(dt);
            bool initializeView = !cameraViewReady;
            float viewBlend = AdvanceCameraView(showingTravelView, dt);
            bool visible = Match == null || Match.IsVisibleSeat(Seat);
            bool sharedShaft = Match != null && Match.SharedShaftView;
            // Keep the shaft behind the growing cabin view until it fills the seat.
            exteriorCamera.enabled = sharedShaft ? Seat == 0 : visible && (showingTravelView || cameraViewBlend > 0f);
            eye.enabled = !sharedShaft && visible && (!showingTravelView || cameraViewBlend < 1f);
            Rect cameraRect = Match != null ? Match.CameraRect(Seat) : new Rect(0, 0, 1, 1);
            eye.targetTexture = null;
            exteriorCamera.targetTexture = null;
            exteriorCamera.rect = sharedShaft ? new Rect(0f, 0f, 1f, 1f) : cameraRect;
            exteriorCamera.aspect = PixelAspect(exteriorCamera.rect);
            eye.rect = BlendCameraRect(cameraRect, CabinTransitionRect(cameraRect), viewBlend);
            eye.depth = exteriorCamera.enabled ? exteriorCamera.depth + 1 : cabinCameraDepth;
            eye.aspect = PixelAspect(eye.rect);
            float collisionKick = collisionImpact > 0f
                ? Mathf.Sin((1f - collisionImpact) * Mathf.PI * 3f) * collisionImpact : 0f;
            float carX = RouteLateralX;
            float outward = Seat == 0 ? -1f : 1f;
            Vector3 carLocal = CrazyTravelLocalPosition(carX, travelFloor);
            carLocal += new Vector3(outward * collisionKick * .42f,
                Mathf.Abs(collisionKick) * .17f, 0f);
            if (bouncerImpact > 0f)
            {
                float elapsed = 1f - bouncerImpact;
                carLocal += new Vector3(Mathf.Sin(elapsed * 39f) * .17f,
                    Mathf.Sin(elapsed * 51f) * .10f, 0f) * bouncerImpact;
            }
            ApplyCarSquash(ref carLocal, dt);
            exteriorCar.localPosition = carLocal;
            exteriorCar.localRotation = CrazyTravelLocalRotation(travelFloor, collisionKick);
            SyncWorldDressing(dt);
            if (!sceneView.autoFrameCabin)
            {
                // Manual edits remain live, including during Play Mode. The
                // camera still rides with its authored parent and viewport.
                cabinCameraHome = authoredCabinCameraHome = eye.transform.localPosition;
                cabinCameraHomeRotation = eye.transform.localRotation;
                cabinFramingReady = false;
                RefreshCabinCameraHome();
            }
            else if (!cameraPaused || !cabinFramingReady)
            {
                if (extendedInterior) FrameCabinDoorways(dt, PixelAspect(cameraRect));
                else cabinFramingReady = true;
                RefreshCabinCameraHome();
            }
            if (!cameraPaused || initializeView) UpdateRideMotion(dt);
            eye.backgroundColor = WorldSky(travelFloor);
            EnsureCrazyRouteMap();
            if (!cameraPaused || initializeView || UsesShaftOverview && exteriorCamera.enabled)
            {
                UpdateCrazyTravelCamera(carLocal, dt);
                ApplyWorldEventCameraAccent();
            }
            exteriorCamera.backgroundColor = UsesShaftOverview ? ShaftPalette(round.ActiveDimension) : WorldSky(travelFloor);
            if (visible && showingTravelView && showPassengerList && !MenuManager.IsOpen)
                UpdateManifestPortraits();
        }

        float AdvanceCameraView(bool travelView, float dt)
        {
            float target = travelView ? 1f : 0f;
            float transitionSeconds = MenuManager.TutorialActive ? .8f : CameraSwitchSeconds;
            cameraViewBlend = cameraViewReady
                ? Mathf.MoveTowards(cameraViewBlend, target, Mathf.Max(0f, dt) / transitionSeconds) : target;
            cameraViewReady = true;
            return Mathf.SmoothStep(0f, 1f, cameraViewBlend);
        }

        static Rect BlendCameraRect(Rect full, Rect preview, float blend)
            => new Rect(Mathf.Lerp(full.x, preview.x, blend), Mathf.Lerp(full.y, preview.y, blend),
                Mathf.Lerp(full.width, preview.width, blend), Mathf.Lerp(full.height, preview.height, blend));

        // The cabin shrinks toward the manifest before the travel view takes over.
        Rect CabinTransitionRect(Rect view)
        {
            float width = view.width * (Match != null && Match.SplitScreen
                ? Mathf.Max(.4f, passengerListWidth) : passengerListWidth);
            float height = width * Screen.width / Mathf.Max(1f, Screen.height) / (16f / 9f);
            height = Mathf.Min(height, view.height * .32f);
            float marginX = view.width * .035f;
            float hudClearance = view.height * .11f;
            return new Rect(view.xMax - width - marginX, view.yMax - height - hudClearance, width, height);
        }

        float PixelAspect(Rect rect)
        {
            return Mathf.Max(.1f, rect.width * Screen.width / Mathf.Max(1f, rect.height * Screen.height));
        }

        void DrawTravelView()
        {
            if (!DisplayBuildingView || !exteriorCamera) return;
            bool sharedShaft = Match != null && Match.SharedShaftView;
            DrawSpeedLines();
            if (!sharedShaft)
                DrawWarpFeedback(exteriorCamera, Match != null ? Match.ShaftViewRect(Seat)
                    : new Rect(0, 0, Screen.width, Screen.height));
            if (!sharedShaft || Seat == 0) DrawWorldEventCue();
            if (!MenuManager.TutorialActive)
            {
                if (!sharedShaft) DrawDestinationBeacons();
                DrawPassengerList();
            }
            DrawPassengerAbilityFeedback();
        }

        void ReleaseCabinPreview() { if (eye) eye.targetTexture = null; }
    }
}

// --- from RuntimeEffects.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    // Scene handles and small temporary effects. Static art lives in prefabs.
    public sealed partial class ElevatorManager
    {
        // State owned by this part of the prototype.
        Camera eye;
        Transform stage, leftDoor, rightDoor, scenery;
        Transform floorLedPanel, floorLedScreen;
        TextMesh floorSign;
        readonly Dictionary<Collider, int> floorButtons = new Dictionary<Collider, int>();
        readonly Dictionary<int, Renderer> floorButtonVisuals = new Dictionary<int, Renderer>();
        readonly HashSet<Collider> openButtons = new HashSet<Collider>();
        readonly HashSet<Collider> closeButtons = new HashSet<Collider>();
        readonly List<TextMesh> controlStatuses = new List<TextMesh>();
        readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        Transform floorLedDigits;
        readonly Renderer[] floorSegmentRenderers = new Renderer[21];
        Vector3 floorLedDigitsHome = new Vector3(0f, 2.78f, .47f);
        Color floorDisplayColor = new Color32(126, 255, 218, 255);
        Vector3 floorSignHome = new Vector3(0, 2.72f, -.18f);

        // Reuse one generated material per color.
        Material Mat(Color color)
        {
            if (materials.TryGetValue(color, out var existing)) return existing;
            // Runtime-generated meshes do not have a serialized renderer reference.
            // Use the Resources material so the player build keeps the URP shader;
            // Shader.Find alone can return null after player shader stripping.
            var template = Resources.Load<Material>("GameJam2Lit");
            var mat = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", .32f);
            materials.Add(color, mat); return mat;
        }

        // Create a primitive relative to its parent.
        Transform Shape(string name, PrimitiveType kind, Vector3 position, Vector3 size, Color color, Transform parent)
        {
            var g = GameObject.CreatePrimitive(kind); g.name = name; g.layer = parent.gameObject.layer;
            g.transform.SetParent(parent, false); g.transform.localPosition = position; g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = Mat(color);
            return g.transform;
        }
        // Create centered world-space text.
        TextMesh Sign(string text, Vector3 position, float size, Color color)
        {
            var g = new GameObject("Sign • " + text); g.transform.SetParent(stage, false); g.transform.localPosition = position;
            var t = g.AddComponent<TextMesh>(); t.text = text; t.fontSize = 64; t.characterSize = size;
            t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center; t.color = color;
            GameTypography.Apply(t, true);
            // TextMesh fronts face negative Z, toward the observation camera.
            return t;
        }

    }
}

// --- from GameAudio.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    // Local clip generation + routing through SfxManager / MusicManager.
    public sealed partial class ElevatorManager
    {
        [Header("Authored audio")]
        public AudioClip backgroundMusic;
        public AudioClip endingDrumSfx;
        public AudioClip clownTalkingSfx;
        public AudioClip[] passengerTalkingSfx = System.Array.Empty<AudioClip>();
        public AudioClip happyDeliverySfx01;
        public AudioClip happyDeliverySfx02;
        public AudioClip angryDeliverySfx01;
        public AudioClip angryDeliverySfx02;
        public AudioClip candyWorldDingSfx;
        public AudioClip grandmaSfx;
        public AudioClip babyCrySfx;
        public AudioClip kickOutSfx01;
        public AudioClip kickOutSfx02;
        public AudioClip someoneBeingKickedOutSfx;
        AudioClip chime, ding, click, buzz, groove, stamp, kickWhoosh, generatedBabyCry;
        int happyDeliverySfxIndex, angryDeliverySfxIndex, kickOutSfxIndex;
        bool generatedGroove;
        float babyCryTimer;
        bool babyComboKnown, babyComboWasCalm;
        WorldBand musicBand;
        bool musicBandKnown;

        void InitializeAudio()
        {
            chime = Tone(660, .28f);
            ding = DingTone();
            click = Tone(420, .08f);
            buzz = Tone(130, .18f);
            stamp = StampTone();
            kickWhoosh = KickWhoosh();
            generatedBabyCry = BabyCryTone();

            if (IsNpc) return;

            groove = backgroundMusic;
            if (groove == null)
            {
                groove = Groove();
                generatedGroove = true;
                Debug.LogWarning("Background music is not assigned; using the built-in placeholder groove.");
            }
            musicBand = BandForFloor(round.Floor);
            musicBandKnown = true;
            MusicManager.Instance?.PlayMusic(groove);
        }

        void UpdateThemeMusic()
        {
            if (IsNpc || round == null || MusicManager.Instance == null) return;
            WorldBand currentBand = BandForFloor(MovementFloor);
            if (!musicBandKnown)
            {
                musicBand = currentBand;
                musicBandKnown = true;
                return;
            }
            if (currentBand == musicBand) return;

            MusicManager.Instance.SetTheme(ThemeForBand(currentBand));
            musicBand = currentBand;
        }

        AudioClip ThemeForBand(WorldBand band)
            => MusicManager.Instance.RoundThemeAt((int)band) ?? groove;

        public void BeginPreRoundMusic()
        {
            if (IsNpc || round == null || MusicManager.Instance == null) return;
            musicBand = BandForFloor(round.Floor);
            musicBandKnown = true;
            MusicManager.Instance.PlayPreRoundMusic(ThemeForBand(musicBand));
        }

        public void PlayEndingDrum() => SfxManager.Instance?.PlaySfx(endingDrumSfx);
        public void PlayClick() => Play(click);

        void PlayPassengerBoardingVoice(Rider rider)
        {
            if (rider == null) return;
            JuiceBoarding(rider);
            if (SfxManager.Instance?.PlayPassengerVoice(rider.Kind, IsNpc ? .38f : .65f) == true) return;
            if (rider.Kind == "CLOWN" || rider.HasFeature(PassengerFeature.SpeedBoost))
            {
                SfxManager.Instance?.PlaySfx(clownTalkingSfx);
                return;
            }
            if (passengerTalkingSfx == null || passengerTalkingSfx.Length == 0) return;
            SfxManager.Instance?.PlaySfx(passengerTalkingSfx[Random.Range(0, passengerTalkingSfx.Length)]);
        }

        AudioClip Tone(float frequency, float seconds)
        {
            const int rate = 22050; var data = new float[(int)(rate * seconds)];
            for (int i = 0; i < data.Length; i++) { float t = i / (float)rate; data[i] = Mathf.Sin(2 * Mathf.PI * frequency * t) * Mathf.Sin(Mathf.PI * i / data.Length) * .5f; }
            var clip = AudioClip.Create("Elevator tone", data.Length, 1, rate, false); clip.SetData(data, 0); return clip;
        }

        AudioClip DingTone()
        {
            const int rate = 22050; const float seconds = 1.05f;
            var data = new float[Mathf.CeilToInt(rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float attack = Mathf.Clamp01(t / .008f);
                float decay = Mathf.Exp(-t * 4.6f);
                float bell = Mathf.Sin(2 * Mathf.PI * 880f * t) * .46f
                           + Mathf.Sin(2 * Mathf.PI * 1320f * t) * .22f
                           + Mathf.Sin(2 * Mathf.PI * 1760f * t) * .10f;
                data[i] = bell * attack * decay;
            }
            var clip = AudioClip.Create("Elevator arrival ding", data.Length, 1, rate, false);
            clip.SetData(data, 0); return clip;
        }

        AudioClip Groove()
        {
            const int rate = 22050; const float bpm = 116; const int beats = 16;
            float beatLength = 60f / bpm, seconds = beats * beatLength;
            var data = new float[Mathf.CeilToInt(rate * seconds)];
            float[] bass = { 130.81f, 164.81f, 196f, 174.61f };
            float[] hook = { 523.25f, 659.25f, 783.99f, 659.25f, 587.33f, 698.46f, 880f, 698.46f };
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate, beat = t / beatLength, half = t % (beatLength * .5f);
                int beatIndex = Mathf.FloorToInt(beat) % beats, bar = beatIndex / 4;
                float beatPhase = t % beatLength, kick = Mathf.Exp(-beatPhase * 18f) * Mathf.Sin(2 * Mathf.PI * (84 - beatPhase * 35) * t) * .20f;
                float bassPhase = t % beatLength, bassLine = Mathf.Sin(2 * Mathf.PI * bass[bar] * t) * Mathf.Exp(-bassPhase * 3.8f) * .12f;
                float clapPhase = beatPhase;
                float noise = Mathf.Repeat(Mathf.Sin(i * 12.9898f) * 43758.5453f, 1f) * 2f - 1f;
                float clap = Mathf.Abs(noise) * Mathf.Exp(-clapPhase * 32f) * ((beatIndex % 4 == 1 || beatIndex % 4 == 3) ? .055f : 0);
                int hookIndex = Mathf.FloorToInt(t / (beatLength * .5f)) % hook.Length;
                float hookPhase = half, melody = Mathf.Sin(2 * Mathf.PI * hook[hookIndex] * t) * Mathf.Exp(-hookPhase * 8f) * .055f;
                float pad = Mathf.Sin(2 * Mathf.PI * bass[bar] * 2f * t) * .018f + Mathf.Sin(2 * Mathf.PI * bass[bar] * 3f * t) * .012f;
                float edge = Mathf.Min(1f, Mathf.Min(t / .035f, (seconds - t) / .035f));
                data[i] = Mathf.Clamp((kick + bassLine + clap + melody + pad) * edge, -.45f, .45f);
            }
            var clip = AudioClip.Create("Crazy Elevator Groove", data.Length, 1, rate, false); clip.SetData(data, 0); return clip;
        }

        AudioClip StampTone()
        {
            const int rate = 22050; const float seconds = .24f;
            var data = new float[Mathf.CeilToInt(rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float thump = Mathf.Sin(2 * Mathf.PI * (145 - 90 * t) * t) * Mathf.Exp(-t * 20f) * .55f;
                float noise = (Mathf.Repeat(Mathf.Sin(i * 91.7f) * 43758.5453f, 1f) * 2f - 1f) * Mathf.Exp(-t * 38f) * .22f;
                data[i] = Mathf.Clamp(thump + noise, -.8f, .8f);
            }
            var clip = AudioClip.Create("Crazy stamp", data.Length, 1, rate, false);
            clip.SetData(data, 0); return clip;
        }

        AudioClip KickWhoosh()
        {
            const int rate = 22050;
            const float duration = .22f;
            var data = new float[Mathf.CeilToInt(rate * duration)];
            float phase = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)data.Length;
                phase += 2 * Mathf.PI * Mathf.Lerp(1100, 220, t) / rate;
                float envelope = Mathf.Sin(t * Mathf.PI);
                data[i] = Mathf.Sin(phase) * envelope * .5f;
            }
            var clip = AudioClip.Create("Passenger kick whoosh", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        AudioClip BabyCryTone()
        {
            const int rate = 22050;
            const float duration = .72f;
            var data = new float[Mathf.CeilToInt(rate * duration)];
            float phase = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float progress = t / duration;
                float pitch = Mathf.Lerp(760f, 520f, progress)
                    + Mathf.Sin(progress * Mathf.PI * 7f) * 95f;
                phase += 2f * Mathf.PI * pitch / rate;
                float envelope = Mathf.Sin(progress * Mathf.PI) * (1f - progress * .25f);
                data[i] = Mathf.Clamp((Mathf.Sin(phase) * .40f
                    + Mathf.Sin(phase * 2.03f) * .10f) * envelope, -.55f, .55f);
            }
            var clip = AudioClip.Create("Baby crying", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void UpdateBabyComboFeedback(float dt)
        {
            if (round == null) return;
            bool babyAboard = round.CryingBabyAboard;
            bool calm = round.BabyCalmedByGrandma;
            if (!babyAboard)
            {
                ResetBabyComboFeedback();
                return;
            }

            if (!babyComboKnown || calm != babyComboWasCalm)
            {
                if (calm)
                {
                    Play(chime, .72f);
                    babyCryTimer = 4.5f;
                }
                else babyCryTimer = 0f;
            }

            if (!calm)
            {
                babyCryTimer -= Mathf.Max(0f, dt);
                if (babyCryTimer <= 0f)
                {
                    Play(babyCrySfx != null ? babyCrySfx : generatedBabyCry, .62f);
                    babyCryTimer = 4.5f;
                }
            }

            babyComboKnown = true;
            babyComboWasCalm = calm;
        }

        void ResetBabyComboFeedback()
        {
            babyCryTimer = 0f;
            babyComboKnown = false;
            babyComboWasCalm = false;
        }

        AudioClip NextAuthoredClip(AudioClip first, AudioClip second, ref int index, AudioClip fallback = null)
        {
            if (first == null && second == null) return fallback;
            AudioClip selected = index++ % 2 == 0 ? first : second;
            return selected != null ? selected : (first != null ? first : second);
        }

        void PlayDeliveryReaction(Rider rider, OffboardResult result, int points)
        {
            confettiTint = rider != null ? PassengerAbilityAccent(rider) : Color.clear;
            JuiceDelivery(result, points, deliveryCombo);
            confettiTint = Color.clear;
            ApplyRivalryDelivery(rider, result, points);
            ApplyPerformanceDelivery(result, points);
            if (result == OffboardResult.WrongFloor)
            {
                Play(NextAuthoredClip(kickOutSfx01, kickOutSfx02, ref kickOutSfxIndex, kickWhoosh), .9f);
                return;
            }

            if (result == OffboardResult.Happy && points > 0)
            {
                if (Seat == 1 && SfxManager.Instance?.PlaySecondSeatCheer(happyDeliverySfxIndex++,
                    IsNpc ? .42f : deliveryCombo > 1 ? .86f : .72f) == true) return;
                Play(NextAuthoredClip(happyDeliverySfx01, happyDeliverySfx02,
                    ref happyDeliverySfxIndex, chime), deliveryCombo > 1 ? 1.05f : .9f);
                if (rider != null && rider.Kind == "ELDERLY") Play(grandmaSfx, .72f);
                return;
            }

            if (points <= 0)
            {
                Play(someoneBeingKickedOutSfx != null ? someoneBeingKickedOutSfx : buzz, .9f);
                return;
            }

            if (result == OffboardResult.Late)
            {
                Play(NextAuthoredClip(angryDeliverySfx01, angryDeliverySfx02,
                    ref angryDeliverySfxIndex, buzz), .9f);
                return;
            }

            Play(click);
        }

        void Play(AudioClip sound, float volumeScale = 1f)
        {
            if (IsNpc && !CrazyElevator.Trailer.TrailerHooks.Active || sound == null) return;
            if (SfxManager.Instance != null) SfxManager.Instance.PlaySfx(sound, volumeScale);
        }

        void OnDestroy()
        {
            ReleaseAbilityIntro();
            ReleaseJuice();
            ReleaseRattle();
            ReleaseWorldDressing();
            ReleaseCabinPreview();
            ReleaseEncounterPreview();
            foreach (var finish in passengerFinishes.Values) Destroy(finish);
            foreach (var m in materials.Values) Destroy(m);
            foreach (var m in transparentDoorMaterials.Values) Destroy(m);
            if (chime) Destroy(chime); if (ding) Destroy(ding); if (click) Destroy(click); if (buzz) Destroy(buzz);
            if (generatedGroove && groove) Destroy(groove);
            if (stamp) Destroy(stamp);
            if (kickWhoosh) Destroy(kickWhoosh);
            if (generatedBabyCry) Destroy(generatedBabyCry);
            if (gameplayKeyIconTexture) Destroy(gameplayKeyIconTexture);
            foreach (var icon in passengerIconTextures.Values)
                if (icon != null) Destroy(icon);
            passengerIconTextures.Clear();
        }
    }
}

// --- from MatchIntegration.cs ---
namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;

    // Match-only hooks. Solo and NPC elevators still run this same controller.
    public sealed partial class ElevatorManager
    {
        public MatchController Match { get; private set; }
        public int Seat { get; private set; }
        public bool IsNpc { get; private set; }
        public bool IntroPlaying => phase == Phase.Intro;
        public bool CountdownPlaying => phase == Phase.Countdown;
        public bool ShiftFinished => round != null && round.Finished;
        public int Points => round != null ? round.Score : 0;
        public int PassengerLoad => round != null ? round.Load : 0;
        public int HappyDeliveries => round != null ? round.Happy : 0;
        public float SecondsLeft => round != null ? round.TimeLeft : ElevatorRound.Duration;
        public int ActiveMinFloor => MinTravelFloor;
        public int ActiveMaxFloor => MaxTravelFloor;
        public float CurrentFloor => BuildingView ? travelFloor : round != null ? round.Floor : 0f;
        public bool Traveling => phase == Phase.Moving || phase == Phase.Docking || phase == Phase.Opening;
        public bool TutorialPassengerViewActive
            => MenuManager.TutorialActive && tutorialPassengerView;
        public bool MovingInShaft => phase == Phase.Moving;
        public bool InPassengerStop => phase == Phase.Opening
            || phase == Phase.Boarding || phase == Phase.Closing;
        public float CollisionFloor => InPassengerStop && round != null
            ? round.Floor : CurrentFloor;
        public bool AtStop => phase == Phase.Boarding && !paused && !ShiftFinished;
        public bool BusyWithPassenger => PersonaBusy;
        public bool IsBoarding => phase == Phase.Boarding && !paused && !ShiftFinished && !PersonaBusy;

        InputManager.SeatInput SeatControls
            => InputManager.Instance != null
                ? InputManager.Instance.ReadForSeat(Seat, Match != null && !IsNpc)
                : default;

        int npcTargetFloor = -1;
        float ViewWidth => Match != null ? Match.ViewRect(Seat).width : Screen.width;
        float ViewHeight => Match != null ? Match.ViewRect(Seat).height : Screen.height;

        public void ConfigureMatch(MatchController match, int seat, bool npc = false)
        {
            Match = match;
            Seat = seat;
            IsNpc = npc;
        }

        // Mirror Inspector tuning so both sides share the same passenger rules.
        public void CopyMatchSettingsTo(ElevatorManager target)
        {
            target.passengerCatalog = passengerCatalog;
            target.extendedInterior = extendedInterior;
            target.personaPrefab = personaPrefab;
            target.candyStartsAtFloor = candyStartsAtFloor;
            target.underwaterStartsAtFloor = underwaterStartsAtFloor;
            target.passengerPatienceBarPrefab = passengerPatienceBarPrefab;
            target.zeroScoreWhenMad = zeroScoreWhenMad;
            target.patienceDurationMultiplier = patienceDurationMultiplier;
            target.compactTopHud = compactTopHud;
            target.passengerSpeechBubblePrefab = passengerSpeechBubblePrefab;
            target.speechDuration = speechDuration;
            target.keepDoorwayClear = keepDoorwayClear;
            target.impairmentGaugePrefab = impairmentGaugePrefab;
            target.handymanShovelPrefab = handymanShovelPrefab;
            target.secondsPerRustLevel = secondsPerRustLevel;
            target.underwaterSpeedMultiplier = underwaterSpeedMultiplier;
            target.underwaterAccelerationMultiplier = underwaterAccelerationMultiplier;
            target.clownSpeedMultiplier = clownSpeedMultiplier;
            target.grandmaSpeedMultiplier = grandmaSpeedMultiplier;
            target.extraGrandmaSpeedMultiplier = extraGrandmaSpeedMultiplier;
            target.minimumGrandmaSpeedMultiplier = minimumGrandmaSpeedMultiplier;
            target.babyCrySfx = babyCrySfx;
            target.floorsPerSecond = floorsPerSecond;
            target.candyFloorsPerSecond = candyFloorsPerSecond;
            target.underwaterFloorsPerSecond = underwaterFloorsPerSecond;
            target.boostAcceleration = boostAcceleration;
            target.maximumTravelSpeed = maximumTravelSpeed;
            target.stopWindow = stopWindow;
            target.showPassengerList = showPassengerList;
            target.passengerListWidth = passengerListWidth;
            target.cabinTravelShake = cabinTravelShake;
            target.shaftTravelShake = shaftTravelShake;
            target.backgroundMusic = null;
        }

        public void StartMatchShift(ElevatorManager poolSource = null, bool countdown = false)
        {
            npcTargetFloor = -1;
            RestartWithPool(poolSource != null ? poolSource.round : null);
            if (countdown) BeginRoundCountdown();
        }

        // The world and passenger cards finish before this countdown begins.
        public void BeginRoundIntroduction()
        {
            BeginPreRoundMusic();
            BeginRoundCountdown();
            BeginDimensionReveal(round != null && round.ActiveDimension >= 0 ? round.ActiveDimension : 0);
        }

        public void BeginRoundCountdown()
        {
            countdownTime = 0f;
            lastCountdownNumber = 0;
            roundStartMusicTransitionRequested = false;
            phase = Phase.Countdown;
            phaseTime = 0f;
        }

        public void SetMatchPaused(bool value) => paused = value;

        public void ApplyMatchCollision(float slowSeconds, float retainedSpeed)
        {
            collisionSlowTimer = Mathf.Max(collisionSlowTimer, slowSeconds);
            collisionImpact = 1f;
            travelVelocity *= Mathf.Clamp01(retainedSpeed);
            boostAxis = 0f;
            boostHeld = false;
            notice = IsNpc ? "BLOCKED — SWITCHING TRACK"
                : "COLLISION! USE " + GameplayHorizontalKeys + " TO SWITCH TRACKS";
        }

        // Move the authored car and its cabin together for a short Bouncer hit.
        public void PulseMatchImpact(bool strong)
        {
            collisionImpact = Mathf.Max(collisionImpact, 1f);
            if (strong) bouncerImpact = 1f;
        }

        public void ApplyMatchBounce(float slowSeconds, float reboundVelocity, bool strong = false)
        {
            if (TryAnchorKnockback(slowSeconds)) return;
            bool knockedFromStop = phase != Phase.Moving;
            // Once a tutorial player is viewing the passengers, collisions may
            // move the elevator but must not switch that player into the shaft
            // view. Keep the flag through later collisions until the tutorial
            // ends; normal gameplay still has no passenger-view override.
            bool keepPassengerView = MenuManager.TutorialActive
                && (tutorialPassengerView || !BuildingView);
            ApplyMatchCollision(slowSeconds, 1f);
            if (!EnterMatchKnockbackTravel()) return;
            // A docked car may retain a previous floor-rail state. A vertical
            // hit must actually put it back on the vertical travel path.
            railRiding = false;
            railVelocity = 0f;
            ClearRouteTurns();
            tutorialPassengerView = keepPassengerView;
            travelDirection = reboundVelocity >= 0f ? 1 : -1;
            travelVelocity = strong ? travelDirection * Mathf.Max(3.2f, Mathf.Abs(reboundVelocity)) : reboundVelocity;
            strongCollisionRecoil = strong;
            collisionRecoilTimer = strong ? 1f : knockedFromStop ? .62f : .48f;
            RetargetNpcAfterCollision();
            notice = knockedFromStop
                ? (IsNpc ? "KNOCKED OFF THE FLOOR!" : "KNOCKED OFF YOUR STOP — RECOVER!")
                : (IsNpc ? "BOUNCED — FINDING A WAY AROUND" : "BOUNCE! USE " + GameplayHorizontalKeys + " TO PASS");
        }

        public float LateralTravelVelocity => railRiding ? railVelocity : 0f;

        public void ApplyMatchLateralBounce(float slowSeconds, int direction)
        {
            if (TryAnchorKnockback(slowSeconds)) return;
            bool knockedFromStop = phase != Phase.Moving;
            ApplyMatchCollision(slowSeconds, 1f);
            if (!EnterMatchKnockbackTravel()) return;
            int floor = Mathf.Clamp(Mathf.RoundToInt(travelFloor), MinTravelFloor, MaxTravelFloor);
            StartRailRide(floor, direction, 3.2f);
            railVelocity = (direction >= 0 ? 1f : -1f) * 3.2f;
            strongCollisionRecoil = true;
            collisionRecoilTimer = 1f;
            if (knockedFromStop) RetargetNpcAfterCollision();
            notice = IsNpc ? "KNOCKED AWAY!" : "KNOCKED AWAY — RECOVER!";
        }

        void RetargetNpcAfterCollision()
        {
            if (!IsNpc || round == null) return;

            // Never let the CPU immediately redock at the floor it was just
            // knocked away from. That is especially visible when it was
            // dropping passengers and its old destination is still current.
            int direction = travelDirection >= 0 ? 1 : -1;
            int target = round.Floor + direction * 2;
            if (target < MinTravelFloor || target > MaxTravelFloor)
            {
                // A rebound at the top/bottom floor must turn the CPU back
                // into the shaft instead of leaving it driving into a bound.
                direction = -direction;
                target = round.Floor + direction * 2;
                travelDirection = direction;
                travelVelocity = direction * Mathf.Abs(travelVelocity);
            }
            npcTargetFloor = Mathf.Clamp(target, MinTravelFloor, MaxTravelFloor);
            npcTargetStop = ElevatorRound.CenterStop;
            npcTargetLaneX = float.NaN;
        }

        bool EnterMatchKnockbackTravel()
        {
            if (phase == Phase.Moving) return true;
            if (phase == Phase.Intro || phase == Phase.Results)
                return false;

            bool alreadyLeftFloor = phase == Phase.Docking;
            CancelPassengerDrag();
            SelectRider(null);
            ClearHandymanRepair();
            ClearInteriorTransfers();
            CloseRequestedBoardingDoors();
            // A collision owns the stop transition. Do not leave a selected
            // destination or passenger-stop animation able to
            // reopen/continue after the struck elevator is knocked away.
            selectedFloor = -1;
            if (!alreadyLeftFloor)
            {
                travelFloor = round.Floor;
                int missed = round.LeaveFloor();
                if (missed > 0)
                    ShowScorePenalty("MISSED STOP", ElevatorRound.MissedStopPenalty * missed);
            }
            passedFloors.Clear();
            passedFloors.Add(round.Floor);
            destination = -1;
            phase = Phase.Moving;
            phaseTime = 0f;
            doors = 0f;
            SetDoors(0f);
            SetControlStatus("KNOCKED AWAY");
            RefreshFloorButtons();
            return true;
        }

        public void ApplyExpressJunction()
        {
            if (phase != Phase.Moving) return;
            float direction = Mathf.Abs(travelVelocity) > .05f
                ? Mathf.Sign(travelVelocity) : travelDirection;
            float boostedSpeed = Mathf.Max(Mathf.Abs(travelVelocity), CruiseSpeed)
                + Mathf.Max(.45f, SpeedLimit * .28f);
            travelVelocity = direction * Mathf.Min(SpeedLimit, boostedSpeed);
            routeBoostPulse = 1f;
            notice = (IsNpc && !CrazyElevator.Trailer.TrailerHooks.Active) ? "CPU CAUGHT THE EXPRESS LINE" : "EXPRESS LINE! FREE SPEED BURST";
            Play(chime, .95f);
        }

        // Player and NPC share the same drop-off: placement, scoring and exit animation.
        public bool NpcDeliver() => DropOffNextRider();

        void TickAutoDropOff(float dt)
        {
            autoDropOffWait -= dt;
            if (autoDropOffWait > 0f) return;
            if (DropOffNextRider()) autoDropOffWait = AutoDropOffSpacing;
        }

        // Returns false when nobody (else) can get off here. Closing the doors forces
        // the rest out even while an exit animation is still playing.
        bool DropOffNextRider(bool force = false)
        {
            if (round == null || (force ? phase != Phase.Boarding : !IsBoarding)) return false;
            foreach (Rider rider in round.Riders)
            {
                // Riders who rage-quit after too many bumps get off at any stop.
                if (!round.Owns(rider) || !round.AtDestination(rider) && !HasFuriousRider(rider)
                    || rider == draggedRider) continue;
                if (!figures.TryGetValue(rider, out Transform figure)) continue;
                if (selectedRider == rider) SelectRider(null);
                cabinPositions.Remove(rider); cabinTileRuns.Remove(rider);
                QueueRiderExit(rider, figure.localPosition);
                return !round.Owns(rider);
            }
            return false;
        }

        public bool NpcBoard()
        {
            if (!IsBoarding || round == null) return false;
            SyncFigures(0);
            foreach (Rider rider in round.Riders)
            {
                if (rider.Boarded || rider.Resolved || !round.IsOffered(rider) || rider.Arrival > 0
                    || !AtPickupLane(rider)) continue;
                if (!HasBoardingSpace(rider)) continue;
                // CPU chooses a door too; the same automatic queue does the pickup.
                OpenBoardingDoor(BoardingDoor.Front);
                return true;
            }
            return false;
        }
    }
}
