using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CrazyElevator.Shared;
using SharedRider = CrazyElevator.Shared.Rider;

namespace CrazyElevator.Managers
{
    // Liam GameManager: pause, timer/score, view mode, reset, dimensions.
    [DefaultExecutionOrder(-500)]
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public const int MaxNumberOfFloors = ElevatorRound.Floors;
        const string DimensionPoolPreference = "CrazyElevator.DimensionPool.Mask";
        const string DimensionPoolVersionPreference = "CrazyElevator.DimensionPool.Version";
        const int DefaultDimensionPoolMask = (1 << ElevatorRound.Dimensions) - 1;

        public DimensionRange[] dimensions =
        {
            new DimensionRange("office", 0, ElevatorRound.FloorsPerDimension - 1),
            new DimensionRange("candyland", ElevatorRound.FloorsPerDimension,
                ElevatorRound.FloorsPerDimension * 2 - 1),
            new DimensionRange("underwater", ElevatorRound.FloorsPerDimension * 2,
                ElevatorRound.FloorsPerDimension * 3 - 1),
            new DimensionRange("mystical forest", ElevatorRound.FloorsPerDimension * 3,
                ElevatorRound.FloorsPerDimension * 4 - 1),
            new DimensionRange("space", ElevatorRound.FloorsPerDimension * 4,
                ElevatorRound.Floors - 1)
        };

        public ElevatorManager Player { get; private set; }
        public ElevatorManager Elevator => Player;
        public PassengerManager Passengers { get; private set; }
        public GameView CurrentView { get; private set; } = GameView.Menu;
        public bool PassengerOverlayVisible { get; private set; }

        public float MainTimer => Player != null ? Player.SecondsLeft : ElevatorRound.Duration;
        public int Score => Player != null ? Player.Points : 0;
        public bool IsPaused => Player != null && Player.IsPaused;

        readonly MatchProgress matchProgress = new MatchProgress();
        const float AbilityIntroSeconds = 3.5f;
        const float GameplayStartCueSeconds = .9f;
        internal const int FinalCountdownSeconds = 10;
        GUIStyle finalCountdownStyle;
        readonly HashSet<string> introducedAbilities = new HashSet<string>();
        readonly Queue<(ElevatorManager actor, string kind, SharedRider rider)> pendingAbilityIntros =
            new Queue<(ElevatorManager actor, string kind, SharedRider rider)>();
        ElevatorManager abilityIntroActor;
        string abilityIntroKind;
        bool abilityIntroActive;
        float abilityIntroTime;
        float gameplayStartCueTime;
        public bool AbilityIntroActive => abilityIntroActive;
        internal int AbilityIntroPaneSeat => abilityIntroActive && abilityIntroKind != "VIP"
            && abilityIntroKind != "BOUNCER" && abilityIntroActor != null
            && abilityIntroActor.Match != null && abilityIntroActor.Match.SplitScreen
            ? abilityIntroActor.Seat : -1;
        public bool IsAbilityIntroActor(ElevatorManager actor)
            => abilityIntroActive && actor != null && abilityIntroActor == actor;
        public const int RoundsToWin = MatchProgress.RoundsToWin;
        public const int RoundsPerMatch = MatchProgress.MaximumRounds;
        public int RoundNumber => matchProgress.RoundNumber;
        public int ActiveDimension => MenuManager.TutorialWillStart
            ? 0 : DimensionForRound(matchProgress.RoundNumber - 1);
        public int PlayerOneWins => matchProgress.PlayerOneWins;
        public int PlayerTwoWins => matchProgress.PlayerTwoWins;
        public bool MatchFinished => matchProgress.Finished;
        public bool RoundRecorded => matchProgress.RoundRecorded;
        public int LastRoundWinner => matchProgress.LastRoundWinner;
        public int MatchWinner => matchProgress.MatchWinner;
        public string ActiveDimensionName => DimensionDisplayName(ActiveDimension);
        public int FirstEnabledDimension => DimensionForRound(0);
        public int NextDimensionIndex => DimensionForRound(matchProgress.RoundNumber);
        public string NextDimensionName => DimensionDisplayName(NextDimensionIndex);

        public static string DimensionDisplayName(int dimension) => dimension == 0 ? "OFFICE"
            : dimension == 1 ? "CANDY" : dimension == 2 ? "UNDERWATER"
            : dimension == 3 ? "MYSTICAL FOREST" : "SPACE";

        public bool IsDimensionEnabled(int dimension)
        {
            if (dimension < 0 || dimension >= ElevatorRound.Dimensions) return false;
            return (CurrentDimensionPoolMask & (1 << dimension)) != 0;
        }

        public int EnabledDimensionCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < ElevatorRound.Dimensions; i++)
                    if (IsDimensionEnabled(i)) count++;
                return count;
            }
        }

        int CurrentDimensionPoolMask
        {
            get
            {
                // Keep existing choices while making the two new worlds available
                // to players who saved a pool before they were added.
                if (PlayerPrefs.GetInt(DimensionPoolVersionPreference, 0) < 1)
                {
                    if (PlayerPrefs.HasKey(DimensionPoolPreference))
                        PlayerPrefs.SetInt(DimensionPoolPreference,
                            PlayerPrefs.GetInt(DimensionPoolPreference) | (1 << 3) | (1 << 4));
                    PlayerPrefs.SetInt(DimensionPoolVersionPreference, 1);
                    PlayerPrefs.Save();
                }
                int mask = PlayerPrefs.GetInt(DimensionPoolPreference, DefaultDimensionPoolMask)
                    & DefaultDimensionPoolMask;
                return mask == 0 ? 1 : mask;
            }
        }

        public bool SetDimensionEnabled(int dimension, bool enabled)
        {
            if (dimension < 0 || dimension >= ElevatorRound.Dimensions) return false;
            int mask = CurrentDimensionPoolMask;
            int next = enabled ? mask | (1 << dimension) : mask & ~(1 << dimension);
            if (next == 0) return false;
            PlayerPrefs.SetInt(DimensionPoolPreference, next);
            PlayerPrefs.Save();
            return true;
        }

        int DimensionForRound(int roundOffset)
        {
            return matchProgress.DimensionForRound(roundOffset);
        }

        int[] RandomDimensionOrder()
        {
            var enabled = new List<int>();
            int mask = CurrentDimensionPoolMask;
            for (int i = 0; i < ElevatorRound.Dimensions; i++)
                if ((mask & (1 << i)) != 0) enabled.Add(i);

            for (int i = enabled.Count - 1; i > 0; i--)
            {
                int swap = Random.Range(0, i + 1);
                int dimension = enabled[i];
                enabled[i] = enabled[swap];
                enabled[swap] = dimension;
            }
            return enabled.ToArray();
        }

        public void ResetMatchProgress()
        {
            StopAbilityIntro();
            pendingAbilityIntros.Clear();
            introducedAbilities.Clear();
            gameplayStartCueTime = 0f;
            matchProgress.Reset();
            matchProgress.SetDimensionOrder(RandomDimensionOrder());
        }

        public void ShowGameplayStartCue()
        {
            gameplayStartCueTime = GameplayStartCueSeconds;
            SfxManager.Instance?.PlayRoundStart();
        }

        public void RequestAbilityIntro(ElevatorManager actor, string kind)
        {
            if (!MenuManager.AbilityCutawaysEnabled || actor == null
                || MenuManager.TutorialActive || string.IsNullOrEmpty(kind)) return;
            // Only show personal effects for a visible player pane.
            if (kind != "BOUNCER" && actor.Match != null && !actor.Match.IsVisibleSeat(actor.Seat)) return;
            string seenKey = AbilityIntroKey(actor, kind);
            if (!introducedAbilities.Add(seenKey)) return;
            pendingAbilityIntros.Enqueue((actor, kind, null));
            if (!AbilityIntroActive) StartNextAbilityIntro();
        }

        static string AbilityIntroKey(ElevatorManager actor, string kind)
            => kind != "BOUNCER" && actor != null && actor.Match != null && actor.Match.SplitScreen
                ? kind + ":" + actor.Seat : kind;

        // The VIP is shared by both players and changes every round, so it is
        // intentionally not part of the per-match ability-introduction set.
        public void RequestVipIntro(ElevatorManager actor, SharedRider rider)
        {
            if (actor == null || rider == null || MenuManager.TutorialActive) return;
            if (CrazyElevator.Trailer.TrailerHooks.Active && !CrazyElevator.Trailer.TrailerHooks.Config.vipIntro) return;
            pendingAbilityIntros.Enqueue((actor, "VIP", rider));
            if (!AbilityIntroActive) StartNextAbilityIntro();
        }

        void StartNextAbilityIntro()
        {
            while (pendingAbilityIntros.Count > 0)
            {
                var next = pendingAbilityIntros.Dequeue();
                if (next.actor == null) continue;
                try
                {
                    if (!next.actor.PrepareAbilityIntro(next.kind, next.rider))
                    {
                        introducedAbilities.Remove(AbilityIntroKey(next.actor, next.kind));
                        Debug.LogWarning("Could not prepare " + next.kind
                            + " ability introduction; it can retry on its next activation.", next.actor);
                        continue;
                    }
                }
                catch (System.Exception error)
                {
                    introducedAbilities.Remove(AbilityIntroKey(next.actor, next.kind));
                    Debug.LogWarning("Could not show " + next.kind + " ability introduction: " + error.Message);
                    next.actor.FinishAbilityIntro();
                    continue;
                }
                abilityIntroActor = next.actor;
                abilityIntroKind = next.kind;
                abilityIntroActive = true;
                abilityIntroTime = 0f;
                return;
            }
        }

        void StopAbilityIntro()
        {
            if (!abilityIntroActive) return;
            if (abilityIntroActor != null) abilityIntroActor.FinishAbilityIntro();
            abilityIntroActor = null;
            abilityIntroKind = null;
            abilityIntroActive = false;
        }
        public void RecordRoundResult(int playerOneScore, int playerTwoScore)
            => matchProgress.RecordResult(playerOneScore, playerTwoScore);
        public void AdvanceRound() => matchProgress.AdvanceRound();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            StartCoroutine(Startup());
        }

        void OnDestroy()
        {
            StopAbilityIntro();
            if (Instance == this) Instance = null;
        }

        IEnumerator Startup()
        {
            yield return null;
            ElevatorManager player = null;
            foreach (var elevator in FindObjectsByType<ElevatorManager>())
            {
                if (elevator != null && elevator.Seat == 0) { player = elevator; break; }
            }
            BindPlayer(player);
            if (MenuManager.IsOpen) GoToView(GameView.Menu);
            else SyncViewFromPlayer();
        }

        public void BindPlayer(ElevatorManager player)
        {
            Player = player;
            if (player == null) return;
            Passengers = player.GetComponent<PassengerManager>();
            if (Passengers == null)
            {
                Debug.LogWarning("PassengerManager missing on player elevator — add it in Main.");
                Passengers = player.gameObject.AddComponent<PassengerManager>();
            }
            Passengers.Bind(player);
            player.BindSession(this);
        }

        public void TogglePause()
        {
            if (MenuManager.IsOpen) return;
            if (Player == null) return;
            bool next = !Player.IsPaused;
            Player.SetPausedPublic(next);
            if (next)
            {
                GoToView(GameView.Pause);
                MenuManager.OpenPause();
            }
            else
            {
                MenuManager.ClosePause();
                SyncViewFromPlayer();
            }
        }

        public void GoToView(GameView view)
        {
            CurrentView = view;
            InputManager.Instance?.SetView(view);
        }

        public void SyncViewFromPlayer()
        {
            if (Player == null) { GoToView(GameView.Menu); return; }
            if (Player.IsPaused) { GoToView(GameView.Pause); return; }
            var viewedPlayer = Player;
            if (viewedPlayer.TutorialPassengerViewActive)
            {
                GoToView(GameView.Passenger);
                return;
            }
            GoToView(viewedPlayer.Traveling ? GameView.ControlElevator : GameView.Passenger);
        }

        public void ResetRound()
        {
            PassengerOverlayVisible = false;
            ResetMatchProgress();
            Player?.ResetRoundPublic();
            SyncViewFromPlayer();
        }

        public void TogglePassengerOverlay()
        {
            PassengerOverlayVisible = !PassengerOverlayVisible;
            MenuManager.TogglePassengerOverlay(PassengerOverlayVisible, Player);
        }

        public DimensionRange DimensionForFloor(int floor)
        {
            if (dimensions == null) return default;
            foreach (var range in dimensions)
                if (range.Contains(floor)) return range;
            return default;
        }

        public void NotifyVictory() => GoToView(GameView.Passenger);

        void Update()
        {
            if (AbilityIntroActive)
            {
                if (abilityIntroActor == null)
                {
                    StopAbilityIntro();
                    StartNextAbilityIntro();
                    return;
                }
                InputManager abilityInput = InputManager.Instance;
                bool skipPressed = abilityInput != null && abilityInput.ReadForSeat(abilityIntroActor.Seat,
                    abilityIntroActor.Match != null).SkipPressed;
                if (!skipPressed && abilityInput != null && abilityIntroActor.Match != null)
                    skipPressed = abilityInput.ReadForSeat(1 - abilityIntroActor.Seat, true).SkipPressed;
                if (skipPressed)
                {
                    StopAbilityIntro();
                    StartNextAbilityIntro();
                    return;
                }
                abilityIntroTime += CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime;
                abilityIntroActor.AnimateAbilityIntro(abilityIntroTime);
                if (abilityIntroTime >= (abilityIntroKind == "VIP" ? ElevatorManager.VipIntroDuration : abilityIntroKind == "HANDYMAN" ? 1.6f : AbilityIntroSeconds))
                {
                    StopAbilityIntro();
                    StartNextAbilityIntro();
                }
                return;
            }
            if (!MenuManager.IsOpen && !IsPaused)
                gameplayStartCueTime = Mathf.Max(0f, gameplayStartCueTime - CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime);
            if (Player == null) return;
            if (MenuManager.IsOpen)
            {
                GoToView(GameView.Menu);
                return;
            }
            if (!IsPaused) SyncViewFromPlayer();

            var currentDimension = DimensionForFloor(Player.DiscreteFloor);
            // MusicManager.Instance?.SetDimension(currentDimension.name);

            var input = InputManager.Instance;
            if (input == null) return;
            // The tutorial owns Esc (exit) and must not open a hidden pause or overlay.
            if (MenuManager.TutorialActive) return;

            if (input.PausePressed)
            {
                if (Player.Match != null) Player.Match.TogglePause();
                else TogglePause();
            }
            if (input.OverlayPressed) TogglePassengerOverlay();
            if (input.MutePressed) MusicManager.Instance?.ToggleMute();
        }

        void OnGUI()
        {
            int introSeat = AbilityIntroPaneSeat;
            if (AbilityIntroActive && abilityIntroActor != null)
            {
                var match = abilityIntroActor.Match;
                bool shared = introSeat < 0;
                abilityIntroActor.DrawAbilityIntro(abilityIntroTime, AbilityIntroView(),
                    shared && match != null && abilityIntroKind != "VIP", !shared);
                if (!shared) DrawFinalCountdown(match.ViewRect(1 - introSeat));
                return;
            }
            if (Player == null || MenuManager.IsOpen || IsPaused || Player.ShiftFinished
                || MenuManager.FullScreenOverlayActive) return;

            if (gameplayStartCueTime > 0f)
                DrawGameplayStartCue();
            else
                DrawFinalCountdown(new Rect(0f, 0f, Screen.width, Screen.height));
        }

        void DrawFinalCountdown(Rect view)
        {
            if (Event.current.type != EventType.Repaint || Player == null || Player.ShiftFinished
                || Player.IntroPlaying || Player.CountdownPlaying || MenuManager.IsOpen
                || MenuManager.TutorialActive || IsPaused) return;
            var match = Player.Match;
            if (match != null && (!match.Running || match.Paused || match.DimensionRevealActive)) return;

            float remaining = MainTimer;
            if (remaining <= 0f || remaining > FinalCountdownSeconds) return;

            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColour = GUI.color;
            Color previousContentColour = GUI.contentColor;
            int previousDepth = GUI.depth;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GUI.depth = -1000;
            GameTypography.ApplyToSkin(GUI.skin);
            finalCountdownStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                padding = new RectOffset(),
                wordWrap = false
            };

            int seconds = Mathf.CeilToInt(remaining);
            float beat = FinalCountdownBeat(remaining);
            float size = Mathf.Min(view.height * .115f, view.width * .21f);
            finalCountdownStyle.fontSize = Mathf.RoundToInt(size * (1f + .16f * beat));
            GUIContent number = new GUIContent(seconds.ToString());
            var label = new Rect(view.x, view.center.y - size, view.width, size * 2f);
            float shadow = Mathf.Max(2f, size * .032f);
            var outline = new Color(.08f, .04f, .10f, .84f);
            MenuPresentation.Label(new Rect(label.x - shadow, label.y, label.width, label.height),
                number, finalCountdownStyle, outline);
            MenuPresentation.Label(new Rect(label.x + shadow, label.y, label.width, label.height),
                number, finalCountdownStyle, outline);
            MenuPresentation.Label(new Rect(label.x, label.y + shadow, label.width, label.height),
                number, finalCountdownStyle, outline);
            MenuPresentation.Label(new Rect(label.x, label.y - shadow, label.width, label.height),
                number, finalCountdownStyle, outline);
            Color numberColour = seconds <= 3
                ? Color.Lerp(MenuPresentation.Coral, MenuPresentation.Paper, .36f)
                : MenuPresentation.Paper;
            MenuPresentation.Label(label, number, finalCountdownStyle, numberColour);

            GUI.matrix = previousMatrix;
            GUI.color = previousColour;
            GUI.contentColor = previousContentColour;
            GUI.depth = previousDepth;
        }

        internal static float FinalCountdownBeat(float remaining)
        {
            float elapsed = Mathf.CeilToInt(remaining) - remaining;
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .30f));
        }

        void DrawGameplayStartCue()
        {
            float elapsed = GameplayStartCueSeconds - gameplayStartCueTime;
            float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .12f));
            float fadeOut = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(gameplayStartCueTime / .32f));
            float alpha = Mathf.Min(fadeIn, fadeOut);
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColour = GUI.color;
            Color previousContentColour = GUI.contentColor;
            int previousDepth = GUI.depth;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GUI.depth = -1000;
            GameTypography.ApplyToSkin(GUI.skin);
            var startStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(Screen.width * .09f,
                    Screen.height * .16f)), 58, 132),
                fontStyle = FontStyle.Bold,
                wordWrap = false
            };
            var label = new Rect(0f, Screen.height * .34f, Screen.width, Screen.height * .3f);
            startStyle.normal.textColor = new Color(.02f, .04f, .08f, alpha * .8f);
            GUI.Label(new Rect(label.x + 3f, label.y + 4f, label.width, label.height), "START!", startStyle);
            startStyle.normal.textColor = new Color(.99f, .97f, .91f, alpha);
            GUI.Label(label, "START!", startStyle);
            GUI.matrix = previousMatrix;
            GUI.color = previousColour;
            GUI.contentColor = previousContentColour;
            GUI.depth = previousDepth;
        }

        Rect AbilityIntroView()
        {
            int seat = AbilityIntroPaneSeat;
            return seat < 0 ? new Rect(0f, 0f, Screen.width, Screen.height)
                : abilityIntroActor.Match.ViewRect(seat);
        }
    }
}
