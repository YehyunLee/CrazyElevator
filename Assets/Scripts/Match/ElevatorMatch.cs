using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using CrazyElevator.Managers;
using CrazyElevator.Shared;
using Game = CrazyElevator.Managers.ElevatorManager;
using SharedRider = CrazyElevator.Shared.Rider;

namespace CrazyElevator.Match
{
    // One shared match; each elevator keeps its own controller and score.
    [DefaultExecutionOrder(-100)]
    public sealed partial class ElevatorMatch : MonoBehaviour
    {
        // The authored solo shaft sits at the centre of the exterior building.
        public const float ShaftCenterX = 9f;
        public Game player;
        [Min(3f)] public float shaftSpacing = 6.8f;
        [Header("Two-track collisions")]
        [Range(.15f, .8f)] public float trackSwitchSeconds = .32f;
        [FormerlySerializedAs("verticalBlockDistance")]
        [Tooltip("Extra world-space breathing room around the visible elevator cars.")]
        [Range(0f, .75f)] public float collisionPadding = .15f;
        [FormerlySerializedAs("collisionSpeedRetained")]
        [Tooltip("How much of the closing speed becomes a short rebound after a vertical hit.")]
        [Range(.15f, 1.1f)] public float collisionBounceStrength = .55f;
        [Range(.4f, 2.5f)] public float collisionSlowSeconds = 1.35f;
        [Header("Elevator trim materials")]
        [SerializeField] Material playerOneCarTrim;
        [SerializeField] Material playerTwoCarTrim;
        public Game Rival { get; private set; }
        public bool Running { get; private set; }
        public bool Paused { get; private set; }
        bool humanRival;
        bool humanPlayer;
        public bool SplitScreen => humanPlayer && humanRival;
        internal bool HasCompetitiveOpponent => SplitScreen || Rival != null && Rival.IsNpc;
        public bool IsVisibleSeat(int seat) => SplitScreen
            || seat == (humanPlayer || !humanRival ? 0 : 1);
        public bool Finished => Running && player != null && Rival != null
            && player.ShiftFinished && Rival.ShiftFinished;
        public int CollisionCount => collisionCount;
        ElevatorScene rivalView;
        Transform rivalShaft;
        readonly Transform[] soloRails = new Transform[2];
        readonly float[] leadGlow = new float[2];
        readonly int[] targetTrack = { 0, 1 };
        readonly float[] trackPosition = { 0f, 1f };
        float collisionCooldown;
        float collisionFlash;
        const float CollisionFlashSeconds = .52f;
        Vector3 collisionPoint;
        Color collisionAccent;
        bool collisionContactActive;
        bool bouncerCollision;
        const int BumpRewardPoints = 50;
        const int ContestedDeliveryBonus = 30;
        const float PickupRefillSeconds = 4f;
        float pickupRefillTime;
        int lastPickupFloor;
        const float DisplacedPickupSeconds = 6f;
        readonly (int floor, int stop, float until)[] displacedPickups = new (int, int, float)[2];
        SharedRider matchVip;
        Texture2D vipBadge;
        int vipClaimSeat = -1;
        const float VipClaimSeconds = 1.1f;
        float vipClaimTime;
        bool hazardEventStarted;
        bool vipRevealStarted;
        float eventMessageTime;
        string eventMessage;
        readonly float[] candyCooldown = { 5f, 5f };
        readonly List<CandyTrail> candyTrails = new List<CandyTrail>();
        sealed class CandyTrail
        {
            public int Seat;
            public Vector3 Position;
            public float Life;
        }
        readonly string[] contestMessages = new string[2];
        readonly float[] contestMessageTimes = new float[2];
        int collisionCount;
        Game tutorialCollisionAttacker, tutorialCollisionTarget;
        bool tutorialCollisionCompleted;
        float tutorialCollisionStartFloor;
        static readonly float[] JunctionFloorPositions = { 2.5f, 12.5f, 19.5f };
        readonly int[] expressTrack = { 0, 1, 0 };
        readonly int[] usedJunctionMask = { 0, 0 };
        readonly float[] expressFlash = { 0f, 0f };
        const float ResultRevealInputAt = 4.9f;
        const float WinnerSpotlightAt = 3.5f;
        float resultRevealStartedAt = -1f;
        int resultActionSelection;
        bool resultActionMoveHeld;
        float resultActionMoveRepeatTimer;
        AudioClip collisionClip;
        ParticleSystem collisionParticles;
        Material collisionParticleMaterial;
        bool dimensionRevealActive;
        bool roundUnlockRevealStage;
        int dimensionRevealIndex = -1;
        float dimensionRevealTime;
        int lastRouletteStep = -1;
        float rouletteAudioSeconds;
        readonly List<int> dimensionRoulette = new List<int>();
        readonly Texture2D[] rouletteArt = new Texture2D[5];
        static readonly string[] RouletteArtNames = { "office", "candy", "underwater", "forest", "space" };
        public bool DimensionRevealActive => dimensionRevealActive;

        void Awake()
        {
            // Main also hosts the title screen; the match activates after both
            // local players confirm the lobby.
            if (!MenuManager.ConsumeDuelRequest())
            {
                enabled = false;
                return;
            }
            // CPU matches are only launchable from the Unity Editor's dev menu.
#if UNITY_EDITOR
            bool cpuRival = MenuManager.ConsumeDevelopmentCpuRivalRequest();
#else
            const bool cpuRival = false;
#endif
            MenuManager.ConsumePlayerTwoRequest();
            humanPlayer = true;
            humanRival = !cpuRival;

            if (player == null || player.sceneView == null)
            {
                Debug.LogError("Assign the player elevator to Elevator Match.", this);
                enabled = false;
                return;
            }
            player.ConfigureMatch(this, 0, false);
            CreateRival();
            collisionClip = CreateCollisionClip();
            collisionParticles = CreateCollisionParticles(player.sceneView.exteriorCar.parent);
        }

        // Reuse authored prefabs, not a second copy of the whole environment.
        void CreateRival()
        {
            var source = player.sceneView;
            rivalView = Instantiate(source);
            rivalView.name = "Player 2 elevator scene";
            Transform duplicateWorld = rivalView.exteriorCar.parent;
            rivalView.exteriorCar.SetParent(source.exteriorCar.parent, false);
            rivalView.exteriorCar.name = "Player 2 exterior car";
            Destroy(duplicateWorld.gameObject);

            // The saved prefab already mounts the cabin and camera on this car.

            foreach (var listener in rivalView.GetComponentsInChildren<AudioListener>(true))
            { listener.enabled = false; Destroy(listener); }
            foreach (var listener in rivalView.exteriorCar.GetComponentsInChildren<AudioListener>(true))
            { listener.enabled = false; Destroy(listener); }
            if (rivalView.clearCamera != null) rivalView.clearCamera.gameObject.SetActive(false);

            // Keep the solo shaft centred, with two equally spaced tracks in 1v1.
            rivalShaft = new GameObject("Duel guide rails").transform;
            rivalShaft.SetParent(source.exteriorCar.parent, false);
            string[] railNames = { "Left guide rail", "Right guide rail" };
            for (int i = 0; i < railNames.Length; i++)
            {
                var rail = source.exteriorCar.parent.Find(railNames[i]);
                if (rail == null) continue;
                soloRails[i] = rail;
                for (int track = 0; track < 2; track++)
                {
                    var copy = Instantiate(rail, rivalShaft, false);
                    copy.name = "Track " + (track + 1) + " " + railNames[i];
                    copy.localPosition += Vector3.right * ((track - .5f) * shaftSpacing);
                }
                rail.gameObject.SetActive(false);
            }

            // Assign references before Awake runs on the rival controller.
            var actor = new GameObject("Player 2 elevator controller");
            actor.SetActive(false);
            Rival = actor.AddComponent<Game>();
            actor.AddComponent<PassengerManager>().Bind(Rival);
            Rival.sceneView = rivalView;
            player.CopyMatchSettingsTo(Rival);
            Rival.ConfigureMatch(this, 1, !humanRival);
#if UNITY_EDITOR
            if (!humanRival)
                actor.AddComponent<NpcElevator>().game = Rival;
#endif
            actor.SetActive(true);
            ApplyCarTrim(source, playerOneCarTrim);
            ApplyCarTrim(rivalView, playerTwoCarTrim);
            ConfigureCameras();
        }

        // The cabin prefab supplies these editable frame renderers. Each match
        // car gets its own authored material; no cabin geometry is duplicated in code.
        static void ApplyCarTrim(ElevatorScene view, Material material)
        {
            if (view == null || material == null) return;
            SetFrameMaterial(view.frontDoorFrame, material);
            SetFrameMaterial(view.leftDoorFrame, material);
            SetFrameMaterial(view.rightDoorFrame, material);
        }

        static void SetFrameMaterial(Renderer[] frame, Material material)
        {
            if (frame == null) return;
            foreach (Renderer part in frame)
                if (part != null) part.sharedMaterial = material;
        }

        // Hit-stop: a few frames of near-freeze sell the weight of a collision.
        const float HitStopTimeScale = .06f;
        float hitStopUntil;
        bool performanceReviewDone;
        bool hitStopActive;

        void BeginHitStop(float seconds)
        {
            if (MenuManager.TutorialActive || Paused || MenuManager.IsOpen) return;
            if (!hitStopActive && !Mathf.Approximately(Time.timeScale, 1f)) return;
            hitStopActive = true;
            hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + seconds);
            Time.timeScale = HitStopTimeScale;
        }

        void EndHitStop()
        {
            if (!hitStopActive) return;
            hitStopActive = false;
            if (Mathf.Approximately(Time.timeScale, HitStopTimeScale)) Time.timeScale = 1f;
        }

        void OnDisable() => EndHitStop();

        void Update()
        {
            if (hitStopActive && (Time.unscaledTime >= hitStopUntil || Paused || MenuManager.IsOpen))
                EndHitStop();
            if (!enabled || player == null) return;
            if (Paused || MenuManager.IsOpen) return;
            float dt = Time.unscaledDeltaTime;
            if (dimensionRevealActive)
            {
                UpdateDimensionReveal(dt);
                return;
            }
            if (MenuManager.RoundPassengerIntroductionActive) return;
            collisionCooldown = Mathf.Max(0f, collisionCooldown - dt);
            collisionFlash = Mathf.Max(0f, collisionFlash - dt);
            expressFlash[0] = Mathf.Max(0f, expressFlash[0] - dt);
            expressFlash[1] = Mathf.Max(0f, expressFlash[1] - dt);
            float switchSpeed = 1f / Mathf.Max(.05f, trackSwitchSeconds);
            float playerTrackBefore = trackPosition[0];
            float rivalTrackBefore = trackPosition[1];
            trackPosition[0] = Mathf.MoveTowards(trackPosition[0], targetTrack[0], switchSpeed * dt);
            trackPosition[1] = Mathf.MoveTowards(trackPosition[1], targetTrack[1], switchSpeed * dt);
            bool playerWasSwitching = !Mathf.Approximately(playerTrackBefore, targetTrack[0]);
            bool rivalWasSwitching = !Mathf.Approximately(rivalTrackBefore, targetTrack[1]);
            // Do not spend the collision cooldown while both cars are merely
            // sharing a floor during their boarding/door transition. The
            // impact must be caused by a car that is actually travelling or
            // changing tracks; the other car may be stopped and valid target.
            bool playerTravelling = player.MovingInShaft
                && (Mathf.Abs(player.TravelVelocity) > .05f || Mathf.Abs(player.LateralTravelVelocity) > .05f);
            bool rivalTravelling = Rival != null && Rival.MovingInShaft
                && (Mathf.Abs(Rival.TravelVelocity) > .05f || Mathf.Abs(Rival.LateralTravelVelocity) > .05f);
            bool carsOverlap = CarsOverlap(player, Rival);
            if (!carsOverlap) collisionContactActive = false;
            if (Running && !Paused && (playerTravelling || rivalTravelling
                    || playerWasSwitching || rivalWasSwitching)
                && carsOverlap)
            {
                bool laneSwitching = playerWasSwitching || rivalWasSwitching;
                bool switchesSeparateCars = laneSwitching && LaneSwitchesSeparateCars();
                if (laneSwitching && !switchesSeparateCars
                    && player.OnMainVerticalTrack && Rival.OnMainVerticalTrack)
                {
                    // Two cars can be forced onto the same track by a bump.
                    // If both request the same lane, restore opposite lanes
                    // according to their current left/right order so they can
                    // peel apart instead of toggling their targets forever.
                    bool playerIsLeft = player.RouteLateralX <= Rival.RouteLateralX;
                    targetTrack[0] = playerIsLeft ? 0 : 1;
                    targetTrack[1] = playerIsLeft ? 1 : 0;
                    switchesSeparateCars = true;
                }

                if (!switchesSeparateCars)
                {
                    trackPosition[0] = playerTrackBefore;
                    trackPosition[1] = rivalTrackBefore;
                    // Keep the requested destinations. Reversing them on each
                    // overlapping frame made a blocked switch oscillate forever.
                    TriggerCollision(player, Rival);
                }
            }

            if (Finished && resultRevealStartedAt < 0f)
            {
                GameManager.Instance?.RecordRoundResult(player.Points, Rival.Points);
                resultRevealStartedAt = Time.unscaledTime;
                resultActionSelection = 0;
                resultActionMoveHeld = false;
                resultActionMoveRepeatTimer = 0f;
                player.PlayEndingDrum();
                ClearShaftItems();
            }

            if (player.IntroPlaying || Rival.IntroPlaying || player.CountdownPlaying
                || Rival.CountdownPlaying || MenuManager.IsOpen) return;
            if (Running && !Finished && !MenuManager.TutorialActive)
            {
                UpdateRivalInteractions(Time.deltaTime);
                int lead = player.HudScore.CompareTo(Rival.HudScore);
                leadGlow[0] = Mathf.MoveTowards(leadGlow[0], lead > 0 ? 1f : 0f, dt * 5f);
                leadGlow[1] = Mathf.MoveTowards(leadGlow[1], lead < 0 ? 1f : 0f, dt * 5f);
            }
            var input = InputManager.Instance;
            if (input == null) return;

            // The round's world briefing precedes its shared countdown.
            if (!Running)
            {
                StartMatch();
                return;
            }
            if (Finished && ResultRevealTime >= ResultRevealInputAt)
            {
                InputManager.SeatInput playerOne = input.ReadForSeat(0, true);
                InputManager.SeatInput playerTwo = input.ReadForSeat(1, true);
                GameManager session = GameManager.Instance;
                if (session != null && session.MatchFinished)
                {
                    float horizontal = Mathf.Abs(playerTwo.Move.x) > Mathf.Abs(playerOne.Move.x)
                        ? playerTwo.Move.x : playerOne.Move.x;
                    UpdateResultActionNavigation(horizontal);
                    if (playerOne.StartPressed || playerOne.ConfirmPressed
                        || playerTwo.StartPressed || playerTwo.ConfirmPressed)
                        ActivateResultAction(resultActionSelection);
                }
                else if (playerOne.StartPressed || playerOne.ConfirmPressed
                    || playerTwo.StartPressed || playerTwo.ConfirmPressed)
                {
                    ContinueMatch();
                }
            }
            // Pause is owned by GameManager so InputManager only fires once.
        }

        // A rematch starts a fresh best-of-three series with a new dimension order.
        public void StartMatch()
        {
            GameManager.Instance?.ResetMatchProgress();
            BeginRound();
        }

        // A tied round advances the world without awarding either player a win.
        public void ContinueMatch()
        {
            if (!Finished) return;
            var session = GameManager.Instance;
            session?.RecordRoundResult(player.Points, Rival.Points);
            if (session == null || session.MatchFinished)
            {
                StartMatch();
                return;
            }
            session.AdvanceRound();
            BeginRound();
        }

        // Both cars receive a fresh clock, passenger pool and starting position.
        void BeginRound()
        {
            EndTutorialCollisionPractice();
            bool practice = MenuManager.TutorialActive;
            Paused = false;
            dimensionRevealActive = false;
            roundUnlockRevealStage = false;
            dimensionRevealIndex = -1;
            dimensionRevealTime = 0f;
            resultRevealStartedAt = -1f;
            resultActionSelection = 0;
            resultActionMoveHeld = false;
            resultActionMoveRepeatTimer = 0f;
            targetTrack[0] = 0; targetTrack[1] = 1;
            trackPosition[0] = 0; trackPosition[1] = 1;
            collisionCooldown = collisionFlash = 0;
            leadGlow[0] = leadGlow[1] = 0f;
            collisionContactActive = false;
            bouncerCollision = false;
            collisionCount = 0;
            System.Array.Clear(displacedPickups, 0, displacedPickups.Length);
            int firstExpressTrack = Random.Range(0, 2);
            expressTrack[0] = firstExpressTrack;
            expressTrack[1] = 1 - firstExpressTrack;
            expressTrack[2] = Random.Range(0, 2);
            usedJunctionMask[0] = usedJunctionMask[1] = 0;
            expressFlash[0] = expressFlash[1] = 0f;
            player.StartMatchShift(countdown: !practice);
            Rival.StartMatchShift(player, countdown: !practice);
            pickupRefillTime = 0f;
            lastPickupFloor = -1;
            if (HasCompetitiveOpponent && !practice)
                for (int i = 0; i < ElevatorRound.DuelPickupLimit; i++) OfferDuelPickup();
            // Promote one waiting passenger to VIP halfway through the live shift.
            matchVip = null;
            vipClaimSeat = -1;
            vipClaimTime = 0f;
            vipRevealStarted = false;
            hazardEventStarted = false;
            performanceReviewDone = false;
            ClearShaftItems();
            eventMessageTime = 0f;
            eventMessage = null;
            candyTrails.Clear();
            candyCooldown[0] = candyCooldown[1] = 5f;
            contestMessageTimes[0] = contestMessageTimes[1] = 0f;
            player.ResetSharedHazardEvent();
            Running = true;
            Paused = false;
            if (!practice) BeginRoundIntroduction();
        }

        // Boarding is reported only after the shared rider was claimed successfully.
        public void PassengerBoarded(Game actor, SharedRider rider)
        {
            if (!Running || MenuManager.TutorialActive || actor == null || rider == null
                || rider != matchVip || rider.BoardedBySeat != actor.Seat) return;
            vipClaimSeat = actor.Seat;
            vipClaimTime = VipClaimSeconds;
        }

        void UpdateRivalInteractions(float dt)
        {
            TickShaftItems(dt);
            if (HasCompetitiveOpponent && !player.ShiftFinished && !Rival.ShiftFinished)
                UpdateDuelPickups(dt);
            vipClaimTime = Mathf.Max(0f, vipClaimTime - dt);
            eventMessageTime = Mathf.Max(0f, eventMessageTime - dt);
            for (int seat = 0; seat < 2; seat++)
            {
                contestMessageTimes[seat] = Mathf.Max(0f, contestMessageTimes[seat] - dt);
                candyCooldown[seat] = Mathf.Max(0f, candyCooldown[seat] - dt);
                Game actor = seat == 0 ? player : Rival;
                if (actor.HasCandyTrail && actor.MovingInShaft && candyCooldown[seat] <= 0f)
                {
                    candyTrails.Add(new CandyTrail { Seat = seat, Position = actor.ShaftWorldPosition, Life = 5f });
                    actor.ShowPassengerAbility("CANDY!", actor.ShaftWorldPosition + Vector3.up * 3f);
                    candyCooldown[seat] = 7f;
                }
            }
            for (int i = candyTrails.Count - 1; i >= 0; i--)
            {
                CandyTrail trail = candyTrails[i];
                trail.Life -= dt;
                Game target = trail.Seat == 0 ? Rival : player;
                Vector3 delta = target.ShaftWorldPosition - trail.Position;
                // Give the rival half a second to see the candy before it can trigger.
                if (trail.Life < 4.5f && target.MovingInShaft
                    && Mathf.Abs(delta.x) < 3f && Mathf.Abs(delta.y) < 3f)
                {
                    target.ApplyCandyTrail();
                    contestMessages[1 - trail.Seat] = "STICKY CANDY!";
                    contestMessages[trail.Seat] = "RIVAL SLOWED!";
                    contestMessageTimes[0] = contestMessageTimes[1] = 2f;
                    GameManager.Instance?.RequestAbilityIntro(trail.Seat == 0 ? player : Rival, "GROUP");
                    candyTrails.RemoveAt(i);
                }
                else if (trail.Life <= 0f) candyTrails.RemoveAt(i);
            }
            GameManager session = GameManager.Instance;
            bool vipRound = session != null && session.RoundNumber >= 2
                && session.RoundNumber <= GameManager.RoundsPerMatch;
            if (vipRound && !vipRevealStarted && player.SecondsLeft <= ElevatorRound.Duration * .5f)
            {
                SharedRider arrivingVip = player.ChooseMatchVip(Rival);
                if (arrivingVip != null)
                {
                    matchVip = arrivingVip;
                    vipRevealStarted = true;
                    GameManager.Instance?.RequestVipIntro(player, matchVip);
                }
            }
            // Performance Review at 1:00 left: the trailing operator gets a Second Chance.
            if (!performanceReviewDone && HasCompetitiveOpponent && player.SecondsLeft <= 60f
                && player.SecondsLeft > 1f && !player.ShiftFinished && !Rival.ShiftFinished)
            {
                performanceReviewDone = true;
                int lead = player.Points - Rival.Points;
                if (lead == 0) eventMessage = "PERFORMANCE REVIEW: NECK AND NECK!";
                else
                {
                    Game leader = lead > 0 ? player : Rival;
                    Game trailer = lead > 0 ? Rival : player;
                    leader.PraiseEmployeeOfTheMonth();
                    trailer.GrantSecondChance();
                    eventMessage = "PERFORMANCE REVIEW: " + (trailer.IsNpc ? "CPU" : "P" + (trailer.Seat + 1))
                        + " GETS A SECOND CHANCE!";
                }
                eventMessageTime = 3.5f;
                SfxManager.Instance?.PlayWorldSelected();
            }
            bool hazardRound = session != null && session.RoundNumber >= 3;
            if (hazardRound && !hazardEventStarted && player.SecondsLeft <= 40f)
            {
                hazardEventStarted = true;
                eventMessage = player.StartSharedHazardEvent();
                if (!string.IsNullOrEmpty(eventMessage)) eventMessageTime = 3.5f;
            }
        }

        void UpdateDuelPickups(float dt)
        {
            if (GameManager.Instance?.AbilityIntroActive == true && AbilityIntroPaneSeat < 0) return;
            ElevatorRound round = player.MatchRound;
            round.ClearTakenDuelPickups();
            if (round.DuelPickups.Count >= ElevatorRound.DuelPickupLimit)
            {
                pickupRefillTime = 0f;
                return;
            }

            pickupRefillTime += dt;
            if (pickupRefillTime < PickupRefillSeconds) return;
            pickupRefillTime = 0f;
            OfferDuelPickup();
        }

        void OfferDuelPickup()
        {
            ElevatorRound round = player.MatchRound;
            SharedRider best = null;
            int bestStop = ElevatorRound.CenterStop;
            float bestCost = float.MaxValue;
            bool preferSide = Random.value < .5f;
            foreach (SharedRider rider in round.Riders)
            {
                int stop = rider.OriginStop;
                if (!round.CanOfferDuelPickup(rider, stop)) continue;

                float firstDistance = player.PickupRouteDistance(rider.Origin, stop);
                float secondDistance = Rival.PickupRouteDistance(rider.Origin, stop);
                float cost = Mathf.Max(firstDistance, secondDistance)
                    + Mathf.Abs(firstDistance - secondDistance) * 1.25f
                    + Random.Range(0f, .75f);
                if (Mathf.Min(firstDistance, secondDistance) < 1f) cost += 5f;
                if (preferSide && stop == ElevatorRound.CenterStop) cost += 2f;
                if (rider.Origin == lastPickupFloor) cost += 2f;
                foreach (SharedRider waiting in round.DuelPickups)
                {
                    if (Mathf.Abs(waiting.Origin - rider.Origin) == 1) cost += 1.5f;
                    if (waiting.Kind == rider.Kind) cost += 1f;
                }
                if (cost >= bestCost) continue;
                best = rider;
                bestStop = stop;
                bestCost = cost;
            }
            if (best != null && round.TryOfferDuelPickup(best, bestStop)) lastPickupFloor = best.Origin;
        }

        bool VipWaiting => matchVip != null && !matchVip.Boarded && !matchVip.Resolved;

        internal bool TryFrameRival(Game actor, out Vector2 rivalPosition, out float blend)
        {
            rivalPosition = default;
            blend = 0f;
            Game other = Other(actor);
            if (!Running || Paused || Finished || other == null || actor.ShiftFinished || other.ShiftFinished)
                return false;

            rivalPosition = other.ShaftRoutePosition;
            Vector2 separation = rivalPosition - actor.ShaftRoutePosition;
            float proximity = 1f - Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(5f, 22f, separation.magnitude));
            float closingSpeed = Vector2.Dot(actor.ShaftRouteVelocity - other.ShaftRouteVelocity,
                separation.normalized);
            float closing = Mathf.InverseLerp(1f, 6f, closingSpeed);
            bool racing = VipWaiting && actor.NearingPickup(matchVip) && other.NearingPickup(matchVip);
            if (!racing && HasCompetitiveOpponent && !MenuManager.TutorialActive)
                foreach (SharedRider rider in player.MatchRound.DuelPickups)
                    if (!rider.Boarded && !rider.Resolved && actor.NearingPickup(rider) && other.NearingPickup(rider))
                    {
                        racing = true;
                        break;
                    }
            blend = proximity * Mathf.Max(racing ? 1f : closing, collisionFlash / CollisionFlashSeconds);
            return blend > 0f;
        }

        void BeginRoundIntroduction()
        {
            player.BeginPreRoundMusic();
            dimensionRevealIndex = GameManager.Instance != null ? GameManager.Instance.ActiveDimension : 0;
            dimensionRoulette.Clear();
            var session = GameManager.Instance;
            if (session != null)
                for (int dimension = 0; dimension < ElevatorRound.Dimensions; dimension++)
                    if (session.IsDimensionEnabled(dimension)) dimensionRoulette.Add(dimension);
            if (dimensionRoulette.Count == 0) dimensionRoulette.Add(dimensionRevealIndex);
            ShuffleDimensionRoulette();
            lastRouletteStep = -1;
            rouletteAudioSeconds = 0f;
            dimensionRoulette.Remove(dimensionRevealIndex);
            dimensionRoulette.Add(dimensionRevealIndex);
            dimensionRevealTime = 0f;
            dimensionRevealActive = true;
            roundUnlockRevealStage = false;
            player.BeginDimensionReveal(dimensionRevealIndex);
            Rival?.BeginDimensionReveal(dimensionRevealIndex);
        }

        // Either human can confirm the shared world preview.
        void UpdateDimensionReveal(float dt)
        {
            if (Paused || MenuManager.IsOpen) return;
            dimensionRevealTime += Mathf.Max(0f, dt);
            if (!roundUnlockRevealStage)
            {
                if (lastRouletteStep < 0 && dimensionRoulette.Count > 1)
                    rouletteAudioSeconds = SfxManager.Instance?.StartRouletteSound() ?? 0f;
                int step = DimensionRouletteStep(dimensionRevealTime);
                if (step != lastRouletteStep)
                {
                    lastRouletteStep = step;
                    if (dimensionRevealTime >= DimensionSpinTime) SfxManager.Instance?.PlayRouletteLock();
                    else if (dimensionRoulette.Count > 1 && rouletteAudioSeconds <= 0f)
                        SfxManager.Instance?.PlayWorldSelectionTick(dimensionRevealTime / DimensionSpinTime);
                }
            }
            float confirmAfter = roundUnlockRevealStage ? Game.DimensionRevealConfirmDelay
                : DimensionRouletteSeconds + Game.DimensionRevealConfirmDelay;
            if (dimensionRevealTime < confirmAfter
                || !(player.DimensionRevealConfirmed || Rival != null && Rival.DimensionRevealConfirmed)) return;

            if (!roundUnlockRevealStage && player.BeginRoundUnlockReveal())
            {
                Rival?.BeginRoundUnlockReveal();
                roundUnlockRevealStage = true;
                dimensionRevealTime = 0f;
                return;
            }

            player.FinishDimensionReveal();
            Rival?.FinishDimensionReveal();
            dimensionRevealActive = false;
            roundUnlockRevealStage = false;
            dimensionRevealIndex = -1;
            dimensionRevealTime = 0f;
            dimensionRoulette.Clear();
            if (!MenuManager.BeginRoundPassengerIntroduction(player, Rival))
            {
                player.BeginRoundCountdown();
                Rival?.BeginRoundCountdown();
            }
        }

        const float DimensionRouletteSeconds = 2.8f;
        float DimensionSpinTime => rouletteAudioSeconds > 0f
            ? Mathf.Clamp(rouletteAudioSeconds, 1.5f, 2.25f) : 2.05f;

        int DimensionRouletteStep(float elapsed)
        {
            int steps = dimensionRoulette.Count * 3;
            if (elapsed >= DimensionSpinTime || steps <= 0) return Mathf.Max(0, steps);
            float progress = Mathf.Clamp01(elapsed / DimensionSpinTime);
            // Slow all the way onto the chosen world. Stopping two cards early
            // left a silent gap, then the winner popped in under a late chime.
            float eased = 1f - Mathf.Pow(1f - progress, 2.6f);
            return Mathf.Min(steps - 1, Mathf.FloorToInt(eased * steps));
        }

        void ShuffleDimensionRoulette()
        {
            for (int i = dimensionRoulette.Count - 1; i > 0; i--)
            {
                int swap = Random.Range(0, i + 1);
                (dimensionRoulette[i], dimensionRoulette[swap]) =
                    (dimensionRoulette[swap], dimensionRoulette[i]);
            }
        }

        void DrawDimensionRoulette()
        {
            if (dimensionRoulette.Count == 0 || Event.current.type != EventType.Repaint) return;
            float elapsed = Mathf.Min(dimensionRevealTime, DimensionRouletteSeconds);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / .22f))
                * (1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01((elapsed - DimensionRouletteSeconds + .22f) / .22f)));
            Color backdrop = new Color(MenuPresentation.Wall.r, MenuPresentation.Wall.g,
                MenuPresentation.Wall.b, .94f * fade);
            GUI.color = MenuPresentation.DisplayColor(backdrop);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            bool spinning = elapsed < DimensionSpinTime;
            int shownDimension = spinning
                ? dimensionRoulette[DimensionRouletteStep(elapsed) % dimensionRoulette.Count]
                : dimensionRevealIndex;

            float scale = MatchHudScale;
            float width = Mathf.Min(Screen.width * .62f, 520f * scale);
            float height = Mathf.Min(Screen.height * .7f, 320f * scale);
            float lockAge = Mathf.Max(0f, elapsed - DimensionSpinTime);
            float lockPulse = spinning ? 0f : Mathf.Sin(Mathf.Clamp01(lockAge / .28f) * Mathf.PI);
            float pop = 1f + .035f * lockPulse;
            width *= pop;
            height *= pop;
            var plate = new Rect((Screen.width - width) * .5f,
                (Screen.height - height) * .5f, width, height);
            Color previousGuiColour = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, fade);
            MenuPresentation.HudPlate(plate, spinning ? MenuPresentation.Brass
                : Color.Lerp(MenuPresentation.Teal, MenuPresentation.Paper, lockPulse * .65f));
            DrawHudLabel(new Rect(plate.x + 8f * scale, plate.y + 3f * scale,
                    plate.width - 16f * scale, 22f * scale),
                "ROUND " + (GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1)
                    + "  ·  " + (spinning ? "SELECTING WORLD" : "WORLD SELECTED"),
                tileCaption, MenuPresentation.Paper);
            if (shownDimension >= 0 && shownDimension < rouletteArt.Length)
            {
                if (rouletteArt[shownDimension] == null)
                    rouletteArt[shownDimension] = Resources.Load<Texture2D>("WorldRoulette/" + RouletteArtNames[shownDimension]);
                Texture2D art = rouletteArt[shownDimension];
                if (art != null)
                    GUI.DrawTexture(new Rect(plate.x + 12f * scale, plate.y + 29f * scale,
                        plate.width - 24f * scale, height - 102f * scale), art, ScaleMode.ScaleToFit, true);
            }
            DrawHudLabel(new Rect(plate.x + 8f * scale, plate.yMax - 68f * scale,
                    plate.width - 16f * scale, 60f * scale),
                GameManager.DimensionDisplayName(shownDimension), sharedClock, MenuPresentation.Paper);
            GUI.color = previousGuiColour;
        }

        float ResultRevealTime => resultRevealStartedAt < 0f
            ? 0f : Time.unscaledTime - resultRevealStartedAt;

        public void TogglePause()
        {
            Paused = !Paused;
            player.SetMatchPaused(Paused);
            Rival.SetMatchPaused(Paused);
            // Tutorial pauses are managed by the tutorial cards themselves.
            if (MenuManager.TutorialActive) return;
            if (Paused)
            {
                MenuManager.OpenPause();
                GameManager.Instance?.GoToView(GameView.Pause);
            }
            else
            {
                MenuManager.ClosePause();
                GameManager.Instance?.SyncViewFromPlayer();
            }
        }

        void ConfigureCameras()
        {
            SetCameraRect(player, 0);
            SetCameraRect(Rival, 1);
            if (player.sceneView.clearCamera != null)
            {
                player.sceneView.clearCamera.gameObject.SetActive(IsVisibleSeat(0));
                player.sceneView.clearCamera.rect = CameraRect(0);
            }
            if (Rival.sceneView.clearCamera != null)
            {
                Rival.sceneView.clearCamera.gameObject.SetActive(IsVisibleSeat(1));
                Rival.sceneView.clearCamera.rect = CameraRect(1);
            }
        }

        void SetCameraRect(Game game, int seat)
        {
            Rect rect = CameraRect(seat);
            game.sceneView.cabinCamera.rect = rect;
            game.sceneView.exteriorCamera.rect = rect;
            game.sceneView.cabinCamera.enabled = IsVisibleSeat(seat);
            game.sceneView.exteriorCamera.enabled = IsVisibleSeat(seat);
            game.sceneView.cabinCamera.targetTexture = null;
            game.sceneView.exteriorCamera.targetTexture = null;
            float aspect = Mathf.Max(.1f, Screen.width * rect.width
                / Mathf.Max(1f, Screen.height * rect.height));
            game.sceneView.cabinCamera.aspect = aspect;
        }

        // Both duel tracks straddle the authored solo shaft at equal distances.
        public float ShaftX(int seat) => ShaftCenterX + (seat - .5f) * shaftSpacing;

        // Lane blend used while switching vertical shafts (not ground-track travel).
        public float LaneX(Game actor)
        {
            int seat = SeatOf(actor);
            return ShaftX(0) + Mathf.SmoothStep(0f, 1f, trackPosition[seat]) * shaftSpacing;
        }

        bool LaneSwitchesSeparateCars()
        {
            float currentDelta = Rival.RouteLateralX - player.RouteLateralX;
            float targetPlayerX = ShaftX(0) + targetTrack[0] * shaftSpacing;
            float targetRivalX = ShaftX(0) + targetTrack[1] * shaftSpacing;
            float targetDelta = targetRivalX - targetPlayerX;
            if (Mathf.Abs(currentDelta) <= .05f) return Mathf.Abs(targetDelta) > .05f;
            return Mathf.Sign(currentDelta) == Mathf.Sign(targetDelta)
                && Mathf.Abs(targetDelta) > Mathf.Abs(currentDelta) + .05f;
        }

        public float ShaftX(Game actor)
        {
            if (actor == null) return ShaftCenterX;
            // Cars own continuous lateral position so ground tracks can move
            // horizontally instead of only flipping between two vertical lanes.
            return actor.RouteLateralX;
        }

        public void SyncTrackFromLateral(Game actor, float lateralX)
        {
            if (actor == null) return;
            int seat = SeatOf(actor);
            int nearest = Mathf.Abs(lateralX - ShaftX(0)) <= Mathf.Abs(lateralX - ShaftX(1)) ? 0 : 1;
            targetTrack[seat] = nearest;
            trackPosition[seat] = nearest;
        }

        public int TrackNumber(Game actor) => targetTrack[SeatOf(actor)] + 1;

        // True while this car is still sliding between the two centre lanes.
        internal bool LaneSwitching(Game actor)
        {
            int seat = SeatOf(actor);
            return !Mathf.Approximately(trackPosition[seat], targetTrack[seat]);
        }

        public int JunctionCount => JunctionFloorPositions.Length;
        public int JunctionSignature => expressTrack[0] | expressTrack[1] << 1 | expressTrack[2] << 2;
        public float JunctionFloor(int index) => JunctionFloorPositions[Mathf.Clamp(index, 0, JunctionFloorPositions.Length - 1)];
        public int ExpressTrack(int index) => expressTrack[Mathf.Clamp(index, 0, expressTrack.Length - 1)];
        public float ExpressFlash(Game actor) => expressFlash[SeatOf(actor)];

        public bool TryGetUpcomingJunction(Game actor, out int junction, out float distance)
        {
            junction = -1;
            distance = float.MaxValue;
            if (!Running || actor == null || !actor.MovingInShaft) return false;
            float direction = Mathf.Sign(actor.TravelVelocity);
            if (Mathf.Abs(direction) < .5f) return false;
            int seat = SeatOf(actor);
            for (int i = 0; i < JunctionFloorPositions.Length; i++)
            {
                if ((usedJunctionMask[seat] & 1 << i) != 0) continue;
                float delta = JunctionFloorPositions[i] - actor.CurrentFloor;
                if (delta * direction <= 0f) continue;
                float candidate = Mathf.Abs(delta);
                if (candidate >= distance || candidate > 1.6f) continue;
                junction = i;
                distance = candidate;
            }
            return junction >= 0;
        }

        // Crossing the highlighted lane gives a readable reward without
        // punishing the safe route. Each junction can trigger once per car.
        public void EvaluateJunction(Game actor, float before, float after)
        {
            if (!Running || actor == null || Mathf.Approximately(before, after)) return;
            int seat = SeatOf(actor);
            bool movingUp = after > before;
            for (int i = 0; i < JunctionFloorPositions.Length; i++)
            {
                int bit = 1 << i;
                if ((usedJunctionMask[seat] & bit) != 0) continue;
                float gate = JunctionFloorPositions[i];
                bool crossed = movingUp ? before < gate && after >= gate : before > gate && after <= gate;
                if (!crossed) continue;
                usedJunctionMask[seat] |= bit;
                if (targetTrack[seat] != expressTrack[i]) continue;
                // Teleports are the visible gates on the floor rails (ElevatorManager.TeleportGates).
                actor.ApplyExpressJunction();
                expressFlash[seat] = 1.15f;
            }
        }

        public void RequestTrack(Game actor, int direction)
        {
            if (!Running || Paused || actor == null || !actor.MovingInShaft || direction == 0) return;
            int seat = SeatOf(actor);
            int requested = Mathf.Clamp(targetTrack[seat] + (direction > 0 ? 1 : -1), 0, 1);
            if (requested == targetTrack[seat]) return;

            targetTrack[seat] = requested;
            SfxManager.Instance?.PlayLaneSwish(actor.IsNpc ? .25f : .5f);
        }

        public bool BeginTutorialCollisionPractice(int attackerSeat)
        {
            EndTutorialCollisionPractice();
            if (!MenuManager.TutorialActive || !Running || player == null || Rival == null
                || attackerSeat < 0 || attackerSeat > 1) return false;
            Game attacker = attackerSeat == 0 ? player : Rival;
            Game target = attackerSeat == 0 ? Rival : player;
            if (attacker.IsNpc) return false;
            tutorialCollisionAttacker = attacker;
            tutorialCollisionTarget = target;
            tutorialCollisionCompleted = false;
            tutorialCollisionStartFloor = attacker.ActiveMinFloor + 2f;
            targetTrack[0] = targetTrack[1] = 0;
            trackPosition[0] = trackPosition[1] = 0f;
            collisionCooldown = collisionFlash = 0f;
            if (!attacker.StageTutorialCollision(tutorialCollisionStartFloor)
                || !target.StageTutorialCollision(attacker.ActiveMinFloor + 3f))
            {
                EndTutorialCollisionPractice();
                return false;
            }
            return true;
        }

        public bool IsTutorialCollisionParticipant(Game actor)
            => MenuManager.TutorialActive && tutorialCollisionAttacker != null
                && (actor == tutorialCollisionAttacker || actor == tutorialCollisionTarget);

        public bool TutorialCollisionTravelAllowed(Game actor)
        {
            if (!IsTutorialCollisionParticipant(actor) || tutorialCollisionCompleted) return true;
            return actor == tutorialCollisionAttacker && actor.TravelInputActive;
        }

        public bool TutorialCollisionPracticeCompleted(int seat)
            => IsTutorialCollisionParticipant(tutorialCollisionAttacker)
                && tutorialCollisionAttacker.Seat == seat && tutorialCollisionCompleted;

        public void EndTutorialCollisionPractice()
        {
            tutorialCollisionAttacker?.StopTutorialCollisionMotion();
            tutorialCollisionTarget?.StopTutorialCollisionMotion();
            tutorialCollisionAttacker = tutorialCollisionTarget = null;
            tutorialCollisionCompleted = false;
            tutorialCollisionStartFloor = 0f;
        }

        // Prevent cars in the same track from passing through each other. A
        // player can escape the block with A/D; the NPC automatically tries the
        // free track after it reaches a blocker.
        public float ConstrainTravel(Game actor, float before, float candidate, ref float velocity)
        {
            if (!Running || actor == null) return candidate;
            // Both learners can practice at the same stop without blocking each other.
            if (MenuManager.TryGetTutorialStopFloor(actor, out _)) return candidate;
            if (IsTutorialCollisionParticipant(actor) && actor == tutorialCollisionAttacker
                && !tutorialCollisionCompleted && candidate < tutorialCollisionStartFloor)
            {
                velocity = Mathf.Max(0f, velocity);
                candidate = tutorialCollisionStartFloor;
            }
            Game other = Other(actor);
            if (other == null || !HorizontallyOverlaps(actor, other)) return candidate;

            // At a shaft boundary the clamped candidate can equal `before`
            // even though the car is still pushing toward the other car.
            // Keep the signed velocity so a stopped boarding elevator at that
            // floor can still be rammed and knocked away.
            float direction = Mathf.Sign(candidate - before);
            if (direction == 0f) direction = Mathf.Sign(velocity);
            if (direction == 0) return candidate;
            // Opening/boarding cars are in the cabin view, but their physical
            // collision position is the docked passenger floor, not a stale
            // travel interpolation value.
            float otherFloor = other.CollisionFloor;
            bool approaching = direction > 0 ? before <= otherFloor : before >= otherFloor;
            if (!approaching) return candidate;

            float contactDistance = VerticalContactDistance(first: actor, second: other);
            float beforeGap = Mathf.Abs(otherFloor - before);
            // If the cars are already touching, let an elevator moving away
            // create separation. Treating a shared starting position as a
            // head-on impact kept both cars pinned against each other.
            if (beforeGap <= contactDistance
                && Mathf.Abs(otherFloor - candidate) > beforeGap + .0001f)
                return candidate;

            // Cars travelling in the same direction form a short queue. Hold
            // the trailing car without bouncing either one; it can resume as
            // soon as the leader opens a car-length gap.
            float gapAhead = (otherFloor - before) * direction;
            if (beforeGap <= contactDistance && gapAhead > 0f
                && Mathf.Abs(other.TravelVelocity) > .05f
                && Mathf.Sign(other.TravelVelocity) == direction)
            {
                velocity = 0f;
                return before;
            }

            float boundary = otherFloor - direction * contactDistance;
            bool blocked = direction > 0 ? candidate >= boundary : candidate <= boundary;
            if (!blocked) return candidate;

            float closingSpeed = Mathf.Abs(velocity - other.TravelVelocity);
            candidate = Mathf.Clamp(boundary, actor.ActiveMinFloor, actor.ActiveMaxFloor);
            velocity = 0f;
            TriggerVerticalCollision(actor, other, direction, closingSpeed);
            if (actor.IsNpc)
                RequestTrack(actor, targetTrack[SeatOf(actor)] == 0 ? 1 : -1);
            return candidate;
        }

        bool HorizontallyOverlaps(Game first, Game second)
        {
            float halfWidths = first.ExteriorCollisionHalfSize.x + second.ExteriorCollisionHalfSize.x;
            return Mathf.Abs(ShaftX(first) - ShaftX(second)) <= halfWidths + collisionPadding;
        }

        float VerticalContactDistance(Game first, Game second)
        {
            float worldDistance = first.ExteriorCollisionHalfSize.y
                + second.ExteriorCollisionHalfSize.y + collisionPadding;
            return worldDistance / Game.ShaftFloorHeight;
        }

        bool CarsOverlap(Game first, Game second)
        {
            if (first == null || second == null || !HorizontallyOverlaps(first, second)) return false;
            float verticalDistance = Mathf.Abs(first.CollisionFloor - second.CollisionFloor)
                * Game.ShaftFloorHeight;
            float combinedHalfHeights = first.ExteriorCollisionHalfSize.y
                + second.ExteriorCollisionHalfSize.y + collisionPadding;
            return verticalDistance <= combinedHalfHeights;
        }

        // A lane-change impact can also knock a stopped car away from its
        // floor. Use the moving car's direction so boarding is not a safe
        // shield against a collision.
        void TriggerCollision(Game first, Game second)
        {
            float direction = 0f;
            if (first != null && Mathf.Abs(first.TravelVelocity) > .05f)
                direction = Mathf.Sign(first.TravelVelocity);
            else if (second != null && Mathf.Abs(second.TravelVelocity) > .05f)
                direction = -Mathf.Sign(second.TravelVelocity);
            float closingSpeed = first != null && second != null
                ? Mathf.Abs(first.TravelVelocity - second.TravelVelocity) : 0f;
            PlayCollision(first, second, direction, closingSpeed,
                TutorialCollisionTarget(first, second));
        }

        void TriggerVerticalCollision(Game first, Game second, float direction, float closingSpeed)
            // ConstrainTravel calls this with the moving elevator first and
            // the elevator it hit second. Keep that target stationary during
            // tutorials so a collision cannot create tutorial momentum.
            => PlayCollision(first, second, direction, closingSpeed,
                MenuManager.TutorialActive ? second : null);

        // Both cars share the same rider. A pickup is a close call only when
        // the other car has already committed to this rider's landing.
        public void NotifyPassengerBoarded(Game actor, CrazyElevator.Shared.Rider rider)
        {
            if (!Running || Paused || MenuManager.TutorialActive || actor == null || rider == null
                || (actor != player && actor != Rival) || rider.BoardedBySeat != actor.Seat)
                return;
            Game other = actor == player ? Rival : player;
            var displaced = displacedPickups[actor.Seat];
            bool claimedAfterBump = displaced.until > 0f && actor.SecondsLeft >= displaced.until
                && rider.Origin == displaced.floor && rider.OriginStop == displaced.stop;
            if (other == null || (!claimedAfterBump && !other.NearingPickup(rider))) return;

            if (claimedAfterBump) displacedPickups[actor.Seat] = default;
            rider.ContestedPickupBonus = ContestedDeliveryBonus;
            if (rider == matchVip) return;
            actor.ShowActionFeedback("STOLEN!", true, true);
            other.ShowActionFeedback("TOO LATE!", false, true);
        }

        void PlayCollision(Game first, Game second, float verticalDirection,
            float closingSpeed, Game tutorialTarget = null)
        {
            if (collisionCooldown > 0f || collisionContactActive) return;
            bool practicePair = IsTutorialCollisionParticipant(first)
                && IsTutorialCollisionParticipant(second);
            Game bumpWinner = MenuManager.TutorialActive || practicePair
                ? null : ResolveBumpWinner(first, second, verticalDirection, closingSpeed);
            Game bumped = bumpWinner == null ? null : bumpWinner == first ? second : first;
            int pickupFloor = -1, pickupStop = -1;
            bool wasPickingUp = bumped != null && bumped.TryGetPickupStop(out pickupFloor, out pickupStop);
            collisionContactActive = true;
            bool practiceHit = practicePair && !tutorialCollisionCompleted
                && verticalDirection != 0f && closingSpeed > .05f
                && tutorialCollisionAttacker.TravelInputActive;
            if (practicePair)
            {
                // This is the one tutorial step where the learner must move the
                // target. The other practice steps keep their collision protection.
                tutorialTarget = null;
                if (practiceHit) tutorialCollisionCompleted = true;
            }
            collisionCooldown = .48f;
            collisionFlash = CollisionFlashSeconds;
            collisionCount++;
            bool firstBoost = (practicePair || !MenuManager.TutorialActive) && first != null && first.HasBouncer;
            bool secondBoost = (practicePair || !MenuManager.TutorialActive) && second != null && second.HasBouncer;
            bouncerCollision = firstBoost || secondBoost;
            // A tutorial collision can still show feedback and stop the
            // incoming elevator, but it must not move the elevator that was
            // hit. Otherwise a passenger-view tutorial card can unexpectedly
            // become an elevator-view card and a stopped car gains momentum.
            if (verticalDirection != 0f)
            {
                float rebound = Mathf.Clamp(closingSpeed * collisionBounceStrength, 1.05f, 2.4f);
                if (first != tutorialTarget && (practicePair || !TutorialInputLocked(first)))
                    ApplyCollisionResponse(first, -verticalDirection * rebound * (secondBoost ? 1.5f : 1f), secondBoost);
                if (second != tutorialTarget && (practicePair || !TutorialInputLocked(second)))
                    ApplyCollisionResponse(second, verticalDirection * rebound * (firstBoost ? 1.5f : 1f), firstBoost);
            }
            else
            {
                // A lane-change bump still jolts both cars, but does not reverse their vertical travel.
                float separation = ShaftX(second) - ShaftX(first);
                int direction = separation > .01f ? 1 : separation < -.01f ? -1
                    : first != null && Mathf.Abs(first.LateralTravelVelocity) > .05f
                        ? (first.LateralTravelVelocity > 0f ? 1 : -1) : 1;
                if (first != tutorialTarget && (practicePair || !TutorialInputLocked(first)))
                {
                    if (secondBoost) first?.ApplyMatchLateralBounce(collisionSlowSeconds, -direction);
                    else first?.ApplyMatchCollision(collisionSlowSeconds, collisionBounceStrength);
                }
                if (second != tutorialTarget && (practicePair || !TutorialInputLocked(second)))
                {
                    if (firstBoost) second?.ApplyMatchLateralBounce(collisionSlowSeconds, direction);
                    else second?.ApplyMatchCollision(collisionSlowSeconds, collisionBounceStrength);
                }
            }
            if (first != null && second != null)
            {
                collisionPoint = (first.ShaftWorldPosition + second.ShaftWorldPosition) * .5f;
                collisionAccent = bumpWinner != null ? SeatAccent(bumpWinner.Seat) : Gold;
                EmitCollisionSparks(collisionPoint);
                if (!MenuManager.TutorialActive)
                {
                    Vector2 recoil = verticalDirection != 0f ? Vector2.down * verticalDirection
                        : first.ShaftRoutePosition - second.ShaftRoutePosition;
                    if (recoil.sqrMagnitude < .01f) recoil = Vector2.left;
                    first.KickShaftCamera(recoil);
                    second.KickShaftCamera(-recoil);
                }
            }
            SfxManager.Instance?.PlaySfx(collisionClip, 1f);
            SfxManager.Instance?.PlayCrashLayer();
            // Squash both cars, puff dust, and freeze for a beat (harder for the Bouncer).
            float impactStrength = Mathf.Clamp(.55f + closingSpeed * .35f, .55f, 1.3f) * (bouncerCollision ? 1.35f : 1f);
            first?.JuiceCollision(impactStrength);
            second?.JuiceCollision(impactStrength);
            // Too many bumps and riders get angry, then rage-quit (ElevatorManager.Rattle.cs).
            if (!practicePair && !MenuManager.TutorialActive)
            {
                first?.RattlePassengers();
                second?.RattlePassengers();
            }
            if (!practicePair) BeginHitStop(bouncerCollision ? .13f : .075f);
            if (bouncerCollision)
            {
                first?.PulseMatchImpact(true);
                second?.PulseMatchImpact(true);
            }

            if (bumpWinner != null && bumpWinner.AwardBumpPoints(BumpRewardPoints, collisionPoint)
                && wasPickingUp && !bumped.TryGetPickupStop(out _, out _))
                displacedPickups[bumpWinner.Seat] = (pickupFloor, pickupStop,
                    Mathf.Max(.001f, bumpWinner.SecondsLeft - DisplacedPickupSeconds));
        }

        static Game ResolveBumpWinner(Game first, Game second, float verticalDirection,
            float closingSpeed)
        {
            if (first == null || second == null) return null;
            bool firstHasBouncer = first.HasBouncer;
            bool secondHasBouncer = second.HasBouncer;
            if (firstHasBouncer != secondHasBouncer)
                return firstHasBouncer ? first : second;
            if (firstHasBouncer) return null;

            // Vertical contact is reported with the advancing car first. For
            // a lateral impact, reward the car carrying more impact momentum;
            // equal-force clashes have no clear winner.
            if (Mathf.Abs(verticalDirection) > .01f && closingSpeed > .05f) return first;
            float firstImpact = Mathf.Abs(first.TravelVelocity) + Mathf.Abs(first.LateralTravelVelocity);
            float secondImpact = Mathf.Abs(second.TravelVelocity) + Mathf.Abs(second.LateralTravelVelocity);
            if (firstImpact - secondImpact > .12f) return first;
            if (secondImpact - firstImpact > .12f) return second;
            return null;
        }

        static Game TutorialCollisionTarget(Game first, Game second)
        {
            if (!MenuManager.TutorialActive || first == null || second == null)
                return null;
            if (first.TutorialPassengerViewActive != second.TutorialPassengerViewActive)
                return first.TutorialPassengerViewActive ? first : second;

            bool firstMoving = first.MovingInShaft && Mathf.Abs(first.TravelVelocity) > .05f;
            bool secondMoving = second.MovingInShaft && Mathf.Abs(second.TravelVelocity) > .05f;
            if (firstMoving != secondMoving)
                return firstMoving ? second : first;
            if (first.InPassengerStop != second.InPassengerStop)
                return first.InPassengerStop ? first : second;
            return null;
        }

        static bool TutorialInputLocked(Game actor)
            => actor != null && InputManager.Instance != null
                && InputManager.Instance.IsTutorialInputLocked(actor.Seat);

        static bool TutorialStartingFloorStationary(Game actor)
            => actor != null && MenuManager.TutorialActive
                && actor.DiscreteFloor == 0
                && Mathf.Abs(actor.TravelVelocity) <= .05f;

        void ApplyCollisionResponse(Game actor, float reboundVelocity, bool strong)
        {
            if (actor == null) return;
            // The opening tutorial position is a stationary staging point. It
            // can still be hit, but must not inherit a rebound or momentum.
            if (TutorialStartingFloorStationary(actor))
                actor.ApplyMatchCollision(collisionSlowSeconds, 1f);
            else actor.ApplyMatchBounce(collisionSlowSeconds, reboundVelocity, strong);
        }

        ParticleSystem CreateCollisionParticles(Transform parent)
        {
            var visual = new GameObject("Collision sparks");
            visual.SetActive(false);
            visual.layer = 31;
            visual.transform.SetParent(parent, false);
            var particles = visual.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = .45f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.22f, .48f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(.08f, .18f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color32(255, 226, 72, 255), new Color32(255, 104, 28, 255));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var particleRenderer = particles.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            particleRenderer.velocityScale = .2f;
            particleRenderer.lengthScale = 2.8f;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                collisionParticleMaterial = new Material(shader) { name = "Runtime collision sparks" };
                particleRenderer.sharedMaterial = collisionParticleMaterial;
            }
            visual.SetActive(true);
            return particles;
        }

        void EmitCollisionSparks(Vector3 position)
        {
            if (collisionParticles == null) return;
            for (int i = 0; i < 28; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float speed = Random.Range(3.5f, 8.5f);
                var spark = new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * speed,
                    startLifetime = Random.Range(.22f, .48f),
                    startSize = Random.Range(.07f, .17f),
                    startColor = Color.Lerp(
                        new Color32(255, 226, 72, 255),
                        new Color32(255, 104, 28, 255), Random.value)
                };
                collisionParticles.Emit(spark, 1);
            }
        }

        int SeatOf(Game actor) => actor == Rival ? 1 : 0;
        Game Other(Game actor) => actor == Rival ? player : Rival;

        static AudioClip CreateCollisionClip()
        {
            const int rate = 22050;
            const float seconds = .34f;
            var data = new float[Mathf.CeilToInt(rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float envelope = Mathf.Exp(-t * 11f);
                float thud = Mathf.Sin(2f * Mathf.PI * (115f - 55f * t) * t) * .62f;
                float metal = Mathf.Sin(2f * Mathf.PI * 760f * t) * Mathf.Exp(-t * 19f) * .19f;
                float noise = (Mathf.Repeat(Mathf.Sin(i * 78.233f) * 43758.5453f, 1f) * 2f - 1f) * .16f;
                data[i] = Mathf.Clamp((thud + metal + noise) * envelope, -.9f, .9f);
            }
            var clip = AudioClip.Create("Elevator track collision", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void OnDestroy()
        {
            EndHitStop();
            ClearShaftItems();
            foreach (var rail in soloRails)
                if (rail != null) rail.gameObject.SetActive(true);
            if (collisionClip != null) Destroy(collisionClip);
            if (collisionParticles != null) Destroy(collisionParticles.gameObject);
            if (collisionParticleMaterial != null) Destroy(collisionParticleMaterial);
            if (vipBadge != null) Destroy(vipBadge);
            if (leadEdgeTexture != null) Destroy(leadEdgeTexture);
            if (resultTheaterMaterial != null) Destroy(resultTheaterMaterial);
            if (Rival != null) Destroy(Rival.gameObject);
            if (rivalView != null && rivalView.exteriorCar != null) Destroy(rivalView.exteriorCar.gameObject);
            if (rivalShaft != null) Destroy(rivalShaft.gameObject);
            if (rivalView != null) Destroy(rivalView.gameObject);
        }
    }
}

// --- MatchScreens ---
namespace CrazyElevator.Match
{
    public sealed partial class ElevatorMatch
    {
        // Keep the duel on one readable map view for the full live round.
        // The split camera remains available for the tutorial and round reveal.
        // One shared full-screen shaft view for every live round and the tutorial;
        // split panes remain only for the world reveal.
        internal bool SharedShaftView => Running && HasCompetitiveOpponent && !Finished
            && !dimensionRevealActive && player != null && Rival != null;

        internal Rect ShaftViewRect(int seat) => SharedShaftView
            ? new Rect(0f, 0f, Screen.width, Screen.height) : ViewRect(seat);

        // Only two human players need separate camera panes.
        public Rect ViewRect(int seat)
        {
            if (!SplitScreen) return new Rect(0, 0, Screen.width, Screen.height);
            float paneWidth = Screen.width * .5f;
            return new Rect(seat * paneWidth + (seat == 1 ? 2 : 0), 0,
                Mathf.Max(1, paneWidth - 2), Mathf.Max(1, Screen.height));
        }

        public Rect CameraRect(int seat)
        {
            return SplitScreen ? new Rect(seat * .5f, 0, .5f, 1) : new Rect(0, 0, 1, 1);
        }
    }
}

// --- MatchHUD ---
namespace CrazyElevator.Match
{
    public sealed partial class ElevatorMatch
    {
        static readonly Color Teal = new Color32(75, 226, 202, 255);
        static readonly Color Coral = new Color32(255, 124, 104, 255);
        static readonly Color Gold = new Color32(255, 205, 82, 255);
        static readonly Color Ink = new Color32(25, 31, 46, 255);
        static readonly string[] VipNavigationArrows = { "←", "↖", "↑", "↗", "→", "↘", "↓", "↙" };
        [System.NonSerialized] GUIStyle heading, text, score, centred, tileCaption, tileValue,
            resultTitle, resultName, resultPoints, resultWinner, roundStatus, sharedClock, sharedScore,
            resultSmall, resultWorld, resultAction, resultKey, resultWinBadge;
        [System.NonSerialized] Material resultTheaterMaterial;
        Texture2D leadEdgeTexture;

        void OnGUI()
        {
            if (player == null || Rival == null) return;
            if (!dimensionRevealActive && !Paused && (player.CountdownPlaying || Rival.CountdownPlaying)) return;
            if (MenuManager.FullScreenOverlayActive) return;
            var previousMatrix = GUI.matrix;
            var previousColour = GUI.color;
            var previousContent = GUI.contentColor;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            GameTypography.ApplyToSkin(GUI.skin);
            MatchStyles();
            if (player.IntroPlaying)
            {
                player.DrawMatchIntroGUI();
                DrawSessionFade(player.SessionFadeAlpha);
                GUI.matrix = previousMatrix;
                GUI.color = previousColour;
                GUI.contentColor = previousContent;
                return;
            }
            if (dimensionRevealActive)
            {
                if (roundUnlockRevealStage)
                    player.DrawRoundUnlockOverlay(new Rect(0f, 0f, Screen.width, Screen.height), dimensionRevealTime);
                else if (dimensionRevealTime < DimensionRouletteSeconds)
                    DrawDimensionRoulette();
                else
                    player.DrawDimensionRevealOverlay(new Rect(0f, 0f, Screen.width, Screen.height),
                        dimensionRevealTime - DimensionRouletteSeconds);
                GUI.matrix = previousMatrix;
                GUI.color = previousColour;
                GUI.contentColor = previousContent;
                return;
            }
            DrawLeadEdges();
            if (IsVisibleSeat(0)) DrawSeat(player, 0, MenuPresentation.Coral);
            if (IsVisibleSeat(1)) DrawSeat(Rival, 1, MenuPresentation.Teal);
            if (SharedShaftView) DrawSharedShaftMap();
            else if (SplitScreen) DrawSplitDivider();
            if (!MenuManager.TutorialActive)
            {
                DrawSharedRoundHUD();
                if (IsVisibleSeat(0)) DrawSeatScoreFlights(player, 0);
                if (IsVisibleSeat(1)) DrawSeatScoreFlights(Rival, 1);
            }
            if (Finished) DrawResultReveal();
            DrawSessionFade(player.SessionFadeAlpha);
            GUI.matrix = previousMatrix;
            GUI.color = previousColour;
            GUI.contentColor = previousContent;
        }

        void DrawLeadEdges()
        {
            if (Event.current.type != EventType.Repaint || !Running || Paused || Finished
                || MenuManager.TutorialActive || player.ShiftFinished) return;
            var session = GameManager.Instance;
            int introSeat = AbilityIntroPaneSeat;
            if (session != null && session.AbilityIntroActive && introSeat < 0) return;

            float remaining = session != null ? session.MainTimer : player.SecondsLeft;
            float urgency = remaining > 0f && remaining <= GameManager.FinalCountdownSeconds
                ? .14f + .18f * GameManager.FinalCountdownBeat(remaining)
                : 0f;
            float musicPulse = MusicManager.Instance != null ? MusicManager.Instance.BassPulse : 0f;
            for (int seat = 0; seat < leadGlow.Length; seat++)
            {
                if (leadGlow[seat] <= .001f || seat == introSeat) continue;
                if (leadEdgeTexture == null)
                    leadEdgeTexture = CreateLeadEdgeTexture();

                Rect view = ViewRect(seat);
                float width = Mathf.Min(view.width * .18f,
                    view.height * (.065f + urgency * .05f + musicPulse * .068f));
                var edge = new Rect(seat == 0 ? view.xMin : view.xMax - width, view.y, width, view.height);
                var uv = seat == 0 ? new Rect(0f, 0f, 1f, 1f) : new Rect(1f, 0f, -1f, 1f);
                Color tint = SeatAccent(seat);
                tint.a = leadGlow[seat] * (.34f + urgency + musicPulse * .19f);
                GUI.color = MenuPresentation.DisplayColor(tint);
                GUI.DrawTextureWithTexCoords(edge, leadEdgeTexture, uv);
            }
            GUI.color = Color.white;
        }

        static Texture2D CreateLeadEdgeTexture()
        {
            const int width = 64;
            var texture = new Texture2D(width, 1, TextureFormat.RGBA32, false)
            {
                name = "Score leader glow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[width];
            for (int x = 0; x < width; x++)
            {
                float opacity = 1f - (float)x / (width - 1);
                pixels[x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * opacity * opacity));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        void DrawSessionFade(float alpha)
        {
            if (alpha <= .001f) return;
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        void MatchStyles()
        {
            if (text != null) return;
            text = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            GameTypography.Apply(text);
            text.normal.textColor = Color.white;
            heading = new GUIStyle(text) { fontSize = 18, fontStyle = FontStyle.Bold };
            GameTypography.Apply(heading, true);
            score = new GUIStyle(heading) { fontSize = 25 };
            GameTypography.Apply(score, true);
            centred = new GUIStyle(heading) { alignment = TextAnchor.MiddleCenter };
            GameTypography.Apply(centred, true);
            roundStatus = new GUIStyle(centred) { fontSize = 13, wordWrap = false };
            GameTypography.Apply(roundStatus, true);
            tileCaption = new GUIStyle(text) { fontSize = 11, fontStyle = FontStyle.Bold };
            GameTypography.Apply(tileCaption, true);
            tileCaption.alignment = TextAnchor.MiddleCenter;
            tileCaption.wordWrap = false;
            tileCaption.normal.textColor = Color.white;
            tileValue = new GUIStyle(score) { fontSize = 24, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            GameTypography.Apply(tileValue, true);
            tileValue.normal.textColor = Color.white;
            sharedClock = new GUIStyle(tileValue) { fontSize = 32, alignment = TextAnchor.MiddleCenter };
            sharedScore = new GUIStyle(tileValue) { fontSize = 40, clipping = TextClipping.Clip };
            resultTitle = new GUIStyle(centred) { fontSize = 18 };
            GameTypography.Apply(resultTitle, true);
            resultTitle.normal.textColor = Color.white;
            resultName = new GUIStyle(centred) { fontSize = 20, alignment = TextAnchor.MiddleLeft };
            GameTypography.Apply(resultName, true);
            resultName.normal.textColor = Color.white;
            resultPoints = new GUIStyle(centred) { fontSize = 88, alignment = TextAnchor.MiddleLeft };
            GameTypography.Apply(resultPoints, true);
            resultPoints.normal.textColor = Color.white;
            resultWinner = new GUIStyle(centred) { fontSize = 58, wordWrap = false };
            GameTypography.Apply(resultWinner, true);
            resultWinner.normal.textColor = Color.white;
            resultSmall = new GUIStyle(resultName) { fontSize = 12 };
            resultSmall.normal.textColor = MenuPresentation.DisplayColor(new Color32(208, 191, 181, 255));
            resultWorld = new GUIStyle(resultName) { fontSize = 28 };
            resultAction = new GUIStyle(centred) { fontSize = 20 };
            resultAction.normal.textColor = MenuPresentation.DisplayColor(MenuPresentation.Ink);
            resultKey = new GUIStyle(centred) { fontSize = 12 };
            resultKey.normal.textColor = MenuPresentation.DisplayColor(MenuPresentation.Ink);
            resultWinBadge = new GUIStyle(resultKey) { fontSize = 11 };
        }

        static void Fill(Rect rect, Color colour)
        {
            Color previous = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        void DrawSplitDivider()
        {
            const float width = 12f;
            float x = Screen.width * .5f;
            MenuPresentation.Paint(new Rect(x - width * .5f, 0, width, Screen.height), MenuPresentation.Ink);
            MenuPresentation.Paint(new Rect(x - width * .5f, 0, 2f, Screen.height), MenuPresentation.Coral);
            MenuPresentation.Paint(new Rect(x + width * .5f - 2f, 0, 2f, Screen.height), MenuPresentation.Teal);
        }

        float MatchHudScale => MenuPresentation.GameplayHudScale(ViewRect(0).width, Screen.height);
        const float ScoreboardWidth = 520f;
        const float SeatInfoWidth = 176f;

        int AbilityIntroPaneSeat => GameManager.Instance != null ? GameManager.Instance.AbilityIntroPaneSeat : -1;

        Rect SharedHudRect(float width, float top, float height)
        {
            float scale = MatchHudScale;
            width *= scale;
            top *= scale;
            height *= scale;
            int introSeat = AbilityIntroPaneSeat;
            if (introSeat < 0) return new Rect((Screen.width - width) * .5f, top, width, height);

            // The ability intro leaves the other player in control of their pane.
            Rect activeView = ViewRect(1 - introSeat);
            width = Mathf.Min(width, activeView.width - (SeatInfoWidth + 28f) * scale);
            float x = introSeat == 0 ? activeView.x + 10f * scale : activeView.xMax - width - 10f * scale;
            return new Rect(x, top, width, height);
        }

        Rect SharedScoreboardRect => SharedShaftView
            ? SharedHudRect(ScoreboardWidth, 7f, 48f) : SharedHudRect(ScoreboardWidth, 8f, 70f);
        Rect SharedRoundStatusRect => SharedShaftView
            ? SharedHudRect(ScoreboardWidth, 59f, 22f) : SharedHudRect(ScoreboardWidth, 84f, 26f);
        // Includes the Boss mood chips under the status bar.
        internal float SharedShaftHudBottom => SharedRoundStatusRect.yMax
            + (Running && !MenuManager.TutorialActive ? BossChipHeight + 6f * MatchHudScale : 0f);
        float BossChipHeight => 22f * MatchHudScale;

        Rect SeatInfoRect(int seat)
        {
            Rect view = ViewRect(seat);
            float scale = MatchHudScale;
            float barWidth = SeatInfoWidth * scale;
            float barX = SplitScreen && seat == 1 ? view.xMax - 8f * scale - barWidth : view.x + 8f * scale;
            bool narrow = !SplitScreen && view.width < (ScoreboardWidth + 2f * (SeatInfoWidth + 16f)) * scale;
            float top = narrow ? SharedRoundStatusRect.yMax + 8f * scale : view.y + 8f * scale;
            return new Rect(barX, top, barWidth, 58f * scale);
        }

        static Rect SharedScoreTile(Rect board, int seat)
        {
            float width = board.width * .34f;
            return new Rect(seat == 0 ? board.x : board.xMax - width, board.y, width, board.height);
        }

        void DrawSeatScoreFlights(Game actor, int seat)
        {
            if (actor == null) return;
            Rect view = ShaftViewRect(seat);
            Vector2 anchor = SharedScoreTile(SharedScoreboardRect, seat).center - view.position;
            anchor.y += (SharedShaftView ? 7f : 11f) * MatchHudScale;
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Translate(new Vector3(view.x, view.y, 0f));
            actor.DrawScoreFlights(view.width, view.height, anchor);
            GUI.matrix = previousMatrix;
        }

        void DrawSeat(Game actor, int seat, Color colour)
        {
            Rect view = ViewRect(seat);
            actor.DrawMatchViewGUI();
            DrawRivalInteractions(actor, seat, view);
            if (SharedShaftView) return;
            DrawPlayerScreenBorder(view, colour);
            if (MenuManager.TutorialActive) return;
            Rect bar = SeatInfoRect(seat);
            MenuPresentation.HudPlate(bar, colour);
            float scale = MatchHudScale;
            Rect badge = new Rect(bar.x + 6f * scale, bar.y + 7f * scale,
                bar.width * .59f - 12f * scale, bar.height - 14f * scale);
            MenuPresentation.Plaque(badge, colour, MenuPresentation.Metal, 2f);
            DrawHudLabel(badge, "PLAYER " + (seat + 1), roundStatus, MenuPresentation.Ink);

            Rect floorTile = Rect.MinMaxRect(badge.xMax + 6f * scale, bar.y, bar.xMax, bar.yMax);
            DrawSeatTile(floorTile, "FLOOR", CurrentFloorNumber(actor).ToString(), MenuPresentation.Paper);
            if (seat == vipClaimSeat && vipClaimTime > 0f && !Finished)
                DrawVipClaim(new Vector2(badge.center.x, bar.yMax + 22f * scale), colour, scale);
        }

        static int CurrentFloorNumber(Game actor) => ElevatorRound.FloorNumber(Mathf.Clamp(
            Mathf.RoundToInt(actor.CurrentFloor), actor.ActiveMinFloor, actor.ActiveMaxFloor));

        void DrawSharedShaftMap()
        {
            if (Event.current.type != EventType.Repaint || player.ShaftCamera == null) return;
            Camera camera = player.ShaftCamera;
            Rect view = ShaftViewRect(0);
            float scale = MatchHudScale;
            player.DrawWarpFeedback(camera, view);
            Rival.DrawWarpFeedback(camera, view);
            DrawCollisionFeedback(view, camera);
            for (int floor = player.ActiveMinFloor; floor <= player.ActiveMaxFloor; floor++)
            {
                // The action zoom can crop the building's left edge: pin floor
                // tags to the screen edge so every visible floor stays labelled.
                Vector3 anchor = player.MapPoint(ShaftCenterX - Game.GroundTrackSpan - 3f, floor);
                Vector3 projected = camera.WorldToScreenPoint(anchor);
                Vector2 position = GuiPoint(projected);
                float edge = view.xMin + 26f * scale;
                position.x = Mathf.Max(position.x, edge);
                if (projected.z > 0f && position.y > SharedShaftHudBottom + 14f * scale
                    && position.y < view.yMax - 12f * scale)
                    DrawMapTag(position, 38f, 25f, "F" + ElevatorRound.FloorNumber(floor), MenuPresentation.Paper);
            }

            foreach (SharedRider rider in player.MatchRound.DuelPickups)
            {
                // Boarding is automatic in the tutorial: no pickup tags there.
                if (MenuManager.TutorialActive || rider.Boarded || rider.Resolved
                    || !player.TryGetWaitingPassengerWorldPosition(rider, out Vector3 worldPosition))
                    continue;
                if (!TryProjectMapPoint(camera, view, worldPosition + Vector3.up * 2.35f, out Vector2 position))
                {
                    // Zoomed in: point at the shared pickup from the screen edge.
                    player.DrawSharedEdgePointer(view, worldPosition + Vector3.up * 2.35f,
                        (rider.IsVip ? "VIP F" : "PICKUP F") + ElevatorRound.FloorNumber(rider.Origin), rider.IsVip);
                    continue;
                }
                DrawPickupMarker(camera, view, rider, worldPosition, position, scale);
            }

            SharedRider firstDrop = MenuManager.TutorialShowsDropoff(player) ? player.NearestDelivery() : null;
            SharedRider secondDrop = MenuManager.TutorialShowsDropoff(Rival) ? Rival.NearestDelivery() : null;
            bool sharedDrop = firstDrop != null && secondDrop != null && firstDrop.Destination == secondDrop.Destination
                && firstDrop.DestinationStop == secondDrop.DestinationStop;
            DrawMapDropoff(camera, view, firstDrop, 0, sharedDrop);
            DrawMapDropoff(camera, view, secondDrop, 1, sharedDrop);
            // Underwater leaks fill the flooding car itself in the shared view.
            player.DrawCarFlood(camera, view);
            Rival.DrawCarFlood(camera, view);

            Vector2 first = GuiPoint(camera.WorldToScreenPoint(player.ShaftWorldPosition));
            Vector2 second = GuiPoint(camera.WorldToScreenPoint(Rival.ShaftWorldPosition));
            bool firstOnLeft = first.x <= second.x;
            DrawMapCar(camera, view, player, 0, firstOnLeft ? -1f : 1f);
            DrawMapCar(camera, view, Rival, 1, firstOnLeft ? 1f : -1f);
            player.DrawRattleBadge(camera, view, scale, player.DrawPowerChips(camera, view, scale));
            Rival.DrawRattleBadge(camera, view, scale, Rival.DrawPowerChips(camera, view, scale));
            DrawShaftItemLabels(camera, view, scale);
            DrawTurnPreview(camera, view, player, 0, scale);
            DrawTurnPreview(camera, view, Rival, 1, scale);
        }

        // The shared pickup: a glowing ring at the rider's feet and a marker above
        // their head, both sized from the rider on screen so they suit any zoom.
        // A VIP gets a bigger gold badge, orbiting sparkles and the +250 bonus.
        // The shared pickup: a compact tag by the rider's head, both sized from the rider on screen so they suit any zoom.
        // The tag sits above the head, or beside it when the HUD leaves no room, so
        // it never covers the passenger. A VIP gets the gold VIP badge and +250.
        void DrawPickupMarker(Camera camera, Rect view, SharedRider rider, Vector3 worldPosition,
            Vector2 fallback, float scale)
        {
            if (!player.TryGetWaitingPassengerScreenRect(rider, camera, out Rect body))
            {
                float guess = 90f * scale;
                body = new Rect(fallback.x - guess * .3f, fallback.y - guess * .4f, guess * .6f, guess);
            }
            bool vip = rider.IsVip;
            Color accent = vip ? Gold : MenuPresentation.Brass;
            float clock = Time.unscaledTime;
            float unit = Mathf.Clamp(body.height / 130f, .75f, 1.35f) * scale * (rider.IsVip ? 1f : Game.NavigationScale);

            // Tag content and size.
            Vector2 tagSize = vip ? new Vector2(84f, 84f) * unit * (1f + .06f * Mathf.Sin(clock * 5f)) : new Vector2(70f, 22f) * unit;
            float gap = 8f * unit;
            float bob = Mathf.Sin(clock * 5f) * 4f * unit;
            float hudBottom = SharedShaftHudBottom + 6f * scale;
            Rect tag = new Rect(body.center.x - tagSize.x * .5f, body.yMin - gap - tagSize.y + bob, tagSize.x, tagSize.y);
            bool above = tag.yMin >= hudBottom;
            if (!above)
            {
                // No room above the head: sit beside it, on the side with more space.
                bool right = body.xMax + gap + tagSize.x <= view.xMax - 8f
                    && (body.center.x < view.center.x || body.xMin - gap - tagSize.x < view.xMin + 8f);
                float x = right ? body.xMax + gap : body.xMin - gap - tagSize.x;
                float y = Mathf.Max(hudBottom, body.yMin + body.height * .15f) + bob;
                tag = new Rect(x, y, tagSize.x, tagSize.y);
            }

            if (vip)
            {
                Vector2 centre = tag.center;
                DrawVipIcon(centre, tagSize.x);
                Rect bonus = new Rect(centre.x - 44f * unit, tag.yMax - 4f * unit, 88f * unit, 24f * unit);
                MenuPresentation.Card(bonus, Gold, true, 2f * unit);
                var bonusStyle = new GUIStyle(roundStatus) { fontSize = Mathf.Max(1, Mathf.RoundToInt(15f * unit)) };
                MenuPresentation.Label(bonus, new GUIContent("VIP +250"), bonusStyle, Ink);
                return;
            }
            MenuPresentation.Card(tag, accent, false, 3f * unit);
            // A small pointer toward the passenger: down when above, sideways when beside.
            Vector2 tip = above ? new Vector2(tag.center.x, tag.yMax)
                : new Vector2(tag.center.x < body.center.x ? tag.xMax : tag.xMin, tag.center.y);
            float nub = 6f * unit;
            Fill(above ? new Rect(tip.x - nub * .5f, tip.y, nub, nub * .7f)
                : new Rect(tip.x - (tag.center.x < body.center.x ? 0f : nub * .7f), tip.y - nub * .5f, nub * .7f, nub), accent);
            var tagStyle = new GUIStyle(roundStatus) { fontSize = Mathf.Max(1, Mathf.RoundToInt(12f * unit)) };
            MenuPresentation.Label(tag, new GUIContent("PICKUP"), tagStyle, MenuPresentation.Ink);
        }

        // A pulsing arrow on the floor rail where a queued sideways turn will
        // happen, so players see that sideways moves start at a floor.
        void DrawTurnPreview(Camera camera, Rect view, Game actor, int seat, float scale)
        {
            if (Event.current.type != EventType.Repaint || !actor.TryGetTurnPreview(out Vector3 world, out int direction)
                || !TryProjectMapPoint(camera, view, world, out Vector2 point)) return;
            float nudge = Mathf.Sin(Time.unscaledTime * 8f) * 5f * scale * direction;
            Vector2 size = new Vector2(46f, 30f) * scale;
            Rect chip = new Rect(point + new Vector2(nudge, 0f) - size * .5f, size);
            MenuPresentation.Card(chip, SeatAccent(seat), false, 3f * scale);
            var arrow = new GUIStyle(centred) { fontSize = Mathf.Max(1, Mathf.RoundToInt(22f * scale)) };
            arrow.normal.textColor = MenuPresentation.DisplayColor(Ink);
            GUI.Label(chip, direction > 0 ? "→" : "←", arrow);
        }

        void DrawMapCar(Camera camera, Rect view, Game actor, int seat, float side)
        {
            if (!TryProjectMapPoint(camera, view, actor.ShaftWorldPosition, out Vector2 centre)) return;
            float scale = MatchHudScale;
            Color accent = SeatAccent(seat);
            float x = Mathf.Clamp(centre.x + side * 54f * scale, view.xMin + 28f * scale, view.xMax - 28f * scale);
            MenuPresentation.Paint(new Rect(Mathf.Min(centre.x, x), centre.y - scale,
                Mathf.Abs(x - centre.x), 2f * scale), accent);
            var label = new Vector2(x, centre.y);
            DrawMapTag(label, 36f, 25f, "P" + (seat + 1), accent, 1.35f);
            if (seat == vipClaimSeat && vipClaimTime > 0f)
                DrawVipClaim(label + new Vector2(0f, 32f * scale), accent, scale);
        }

        void DrawMapDropoff(Camera camera, Rect view, SharedRider rider, int seat, bool sharedDrop)
        {
            if (rider == null) return;
            if (!TryProjectMapPoint(camera, view, player.MapLanding(rider), out Vector2 position))
            {
                player.DrawSharedEdgePointer(view, player.MapLanding(rider) + Vector3.up * 1.6f,
                    "P" + (seat + 1) + "  F" + ElevatorRound.FloorNumber(rider.Destination), rider.IsVip, DropColour(seat),
                    seat == 0 ? -1 : 1);
                return;
            }
            // The landing glows in the player's colour under a big bouncing arrow and tag.
            const float boost = Game.NavigationScale;
            float scale = MatchHudScale * boost;
            Color accent = DropColour(seat);
            float x = position.x + (sharedDrop ? (seat == 0 ? -1f : 1f) * 44f * scale : 0f);
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 6f);
            MenuPresentation.Paint(new Rect(x - 36f * scale, position.y - 4f * scale, 72f * scale, 8f * scale),
                new Color(accent.r, accent.g, accent.b, .55f + .45f * pulse));
            float arrow = 50f * scale;
            float bounce = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)) * 9f * scale;
            var arrowCentre = new Vector2(x, position.y - 8f * scale - arrow * .5f - bounce);
            player.DrawBeaconArrow(arrowCentre, 90f, arrow, accent);
            DrawMapTag(new Vector2(x, arrowCentre.y - arrow * .5f - 16f * scale),
                40f, 25f, "P" + (seat + 1), accent, boost, MenuPresentation.Paper);
        }

        void DrawMapTag(Vector2 centre, float width, float height, string title, Color accent, float boost = 1f,
            Color? text = null)
        {
            float scale = MatchHudScale * boost;
            Vector2 size = new Vector2(width, height) * scale;
            var tag = new Rect(centre - size * .5f, size);
            MenuPresentation.Paint(new Rect(tag.x, tag.y + 3f * scale, tag.width, tag.height), MenuPresentation.Ink);
            MenuPresentation.Paint(tag, accent);
            int font = roundStatus.fontSize;
            roundStatus.fontSize = Mathf.RoundToInt(font * boost);
            DrawHudLabel(tag, title, roundStatus, text ?? MenuPresentation.Ink);
            roundStatus.fontSize = font;
        }

        static bool TryProjectMapPoint(Camera camera, Rect view, Vector3 worldPosition, out Vector2 point)
        {
            Vector3 projected = camera.WorldToScreenPoint(worldPosition);
            point = GuiPoint(projected);
            return projected.z > 0f && view.Contains(point);
        }

        void DrawRivalInteractions(Game actor, int seat, Rect view)
        {
            const float markerHeight = 28f;
            const float hudGap = 8f;
            float hintTop = SharedRoundStatusRect.yMax + hudGap;
            if (IsTutorialCollisionParticipant(actor) && actor == tutorialCollisionAttacker)
            {
                Camera tutorialCamera = actor.sceneView != null ? actor.sceneView.exteriorCamera : null;
                if (tutorialCamera != null && tutorialCamera.enabled)
                {
                    Vector3 target = tutorialCamera.WorldToScreenPoint(tutorialCollisionTarget.ShaftWorldPosition
                        + Vector3.up * (tutorialCollisionTarget.ExteriorCollisionHalfSize.y + .6f));
                    if (target.z > 0f)
                    {
                        float x = Mathf.Clamp(target.x, view.x + 60f, view.xMax - 60f);
                        float markerTop = view.y + 174f * MatchHudScale;
                        float y = Mathf.Clamp(Screen.height - target.y - markerHeight,
                            markerTop, Mathf.Max(markerTop, view.yMax - 80f - markerHeight));
                        Rect marker = new Rect(x - 54f, y, 108f, markerHeight);
                        Fill(marker, Ink);
                        var targetLabel = new GUIStyle(centred) { fontSize = 18 };
                        targetLabel.normal.textColor = Gold;
                        GUI.Label(marker, "↓ RIVAL", targetLabel);
                    }
                }
            }
            if (MenuManager.TutorialActive || Finished || actor.IntroPlaying || actor.CountdownPlaying) return;
            var label = new GUIStyle(centred)
                { fontSize = Mathf.Clamp(Mathf.RoundToInt(view.width * .032f), 13, 20), wordWrap = false };
            if (contestMessageTimes[seat] > 0f || eventMessageTime > 0f && (!SharedShaftView || seat == 0))
            {
                float messageY = Mathf.Max(hintTop, SharedShaftHudBottom + hudGap);
                Rect message = new Rect(view.x + view.width * .15f, messageY, view.width * .7f, 38f);
                Fill(message, new Color(Ink.r, Ink.g, Ink.b, .88f));
                label.normal.textColor = contestMessageTimes[seat] > 0f ? Gold : Coral;
                var content = new GUIContent(contestMessageTimes[seat] > 0f ? contestMessages[seat] : eventMessage);
                while (label.fontSize > 1 && label.CalcSize(content).x > message.width - 12f)
                    label.fontSize--;
                GUI.Label(message, content, label);
            }
            else if (!SharedShaftView && !actor.Traveling && actor.NearestDuelPickup() is SharedRider pickup
                && (actor.DiscreteFloor != pickup.Origin || actor.DiscreteStop != pickup.OriginStop))
            {
                float scale = MatchHudScale;
                var hint = new Rect(view.center.x - 105f * scale, hintTop, 210f * scale, 26f * scale);
                MenuPresentation.HudPlate(hint, MenuPresentation.Brass);
                DrawHudLabel(hint, "PICKUP  " + Game.StopTag(pickup.Origin, pickup.OriginStop),
                    roundStatus, MenuPresentation.Paper);
            }
            if (SharedShaftView && seat != 0) return;
            if (SharedShaftView) view = ShaftViewRect(seat);
            Camera camera = SharedShaftView || actor.Traveling ? actor.ShaftCamera : actor.CabinCamera;
            if (camera == null || !camera.enabled) return;
            if (actor.Traveling && !SharedShaftView)
            {
                DrawVipNavigator(actor, view, camera);
                DrawMapCar(camera, view, actor, seat, seat == 0 ? -1f : 1f);
                DrawCollisionFeedback(view, camera);
            }
            foreach (CandyTrail trail in candyTrails)
            {
                Vector3 point = camera.WorldToScreenPoint(trail.Position);
                float x = point.x, y = Screen.height - point.y;
                if (point.z <= 0f || x < view.x + 20f || x > view.xMax - 20f || y < view.y + 60f || y > view.yMax - 25f) continue;
                var candy = new GUIStyle(centred) { fontSize = 38, alignment = TextAnchor.MiddleCenter };
                candy.normal.textColor = trail.Seat == seat ? Gold : Coral;
                GUI.Label(new Rect(x - 24f, y - 19f, 48f, 42f), "●", candy);
                Rect tag = new Rect(x - 43f, y - 35f, 86f, 22f);
                Fill(tag, new Color(Ink.r, Ink.g, Ink.b, .9f));
                label.normal.textColor = candy.normal.textColor;
                label.fontSize = 13;
                GUI.Label(tag, "STICKY", label);
            }
        }

        void DrawVipNavigator(Game actor, Rect view, Camera camera)
        {
            if (!VipWaiting || Event.current.type != EventType.Repaint
                || player == null || !player.TryGetWaitingPassengerWorldPosition(matchVip, out Vector3 worldPosition)) return;

            Vector3 projected = camera.WorldToScreenPoint(worldPosition + Vector3.up * 3.1f);
            Vector2 target = GuiPoint(projected);
            Vector2 direction = target - view.center;
            if (projected.z < 0f) direction = -direction;

            float scale = MatchHudScale;
            float sideInset = 42f * scale;
            Rect safeView = Rect.MinMaxRect(view.xMin + sideInset, SharedRoundStatusRect.yMax + 36f * scale,
                view.xMax - sideInset, view.yMax - 88f * scale);
            if (safeView.width <= 0f || safeView.height <= 0f) return;

            bool targetVisible = projected.z > 0f && safeView.Contains(target);
            Vector2 marker = target;
            if (!targetVisible)
            {
                if (direction.sqrMagnitude < .01f)
                    direction = new Vector2(0f, matchVip.Origin >= actor.CurrentFloor ? -1f : 1f);
                direction.Normalize();
                Vector2 center = safeView.center;
                float xDistance = Mathf.Abs(direction.x) > .001f
                    ? (safeView.width * .5f) / Mathf.Abs(direction.x) : float.MaxValue;
                float yDistance = Mathf.Abs(direction.y) > .001f
                    ? (safeView.height * .5f) / Mathf.Abs(direction.y) : float.MaxValue;
                marker = center + direction * Mathf.Min(xDistance, yDistance);
            }

            float size = 44f * scale;
            if (targetVisible)
            {
                float clock = Time.unscaledTime;
                float bob = Mathf.Sin(clock * 6f) * 4f * scale;
                DrawVipIcon(marker + Vector2.up * (bob - 16f * scale), size);
                Vector3 landing = camera.WorldToScreenPoint(worldPosition);
                float wave = Mathf.Repeat(clock * .75f, 1f);
                if (landing.z > 0f && safeView.Contains(GuiPoint(landing)))
                    DrawRivalPulse(GuiPoint(landing), new Vector2(1f, .36f)
                        * (28f + 50f * wave) * scale, Gold, (1f - wave) * .9f, 3f * scale);
                if (player.NearingPickup(matchVip) && Rival.NearingPickup(matchVip))
                {
                    DrawVipApproach(camera, view, marker, player, -1f, clock, scale);
                    DrawVipApproach(camera, view, marker, Rival, 1f, clock, scale);
                }
                return;
            }

            DrawVipIcon(marker - direction * 42f * scale, size);
            Rect arrowBounds = new Rect(marker.x - size * .5f, marker.y - size * .5f, size, size);
            Fill(arrowBounds, Ink);
            var arrow = new GUIStyle(centred)
            {
                fontSize = Mathf.Max(1, Mathf.RoundToInt(size * .72f)),
                wordWrap = false
            };
            arrow.normal.textColor = Gold;
            GUI.Label(arrowBounds, NavigationArrow(direction), arrow);
        }

        static string NavigationArrow(Vector2 direction)
        {
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            int index = Mathf.RoundToInt((angle + 180f) / 45f) % VipNavigationArrows.Length;
            return VipNavigationArrows[index];
        }

        static Color SeatAccent(int seat) => seat == 0 ? MenuPresentation.Coral : MenuPresentation.Teal;
        // Strong red and blue for where each player drops off, readable at a glance on any world.
        static Color DropColour(int seat) => seat == 0 ? new Color32(232, 52, 48, 255) : new Color32(36, 112, 236, 255);
        static Vector2 GuiPoint(Vector3 projected) => new Vector2(projected.x, Screen.height - projected.y);

        void DrawVipIcon(Vector2 center, float size)
        {
            if (vipBadge == null) vipBadge = PassengerIconLibrary.CreatePassengerBadge("VIP", Gold, Ink, Gold);
            GUI.DrawTexture(new Rect(center.x - size * .5f, center.y - size * .5f, size, size), vipBadge);
        }

        void DrawVipApproach(Camera camera, Rect view, Vector2 target, Game actor, float side, float clock, float scale)
        {
            Vector2 start = GuiPoint(camera.WorldToScreenPoint(actor.ShaftWorldPosition));
            Vector2 fromTarget = (start - target).normalized;
            if ((start - target).sqrMagnitude < 16f * scale * scale) fromTarget = Vector2.right * side;
            // Keep the two colors readable when both cars are on one shaft.
            Vector2 across = new Vector2(-fromTarget.y, fromTarget.x);
            float beat = Mathf.Repeat(clock * 1.35f, 1f);
            Vector2 tip = target + fromTarget * ((65f - 31f * beat) * scale) + across * (side * 8f * scale);
            Rect arrowBounds = new Rect(tip.x - 18f * scale, tip.y - 18f * scale, 36f * scale, 36f * scale);
            if (!view.Contains(arrowBounds.min) || !view.Contains(arrowBounds.max)) return;
            var arrow = new GUIStyle(centred) { fontSize = Mathf.Max(1, Mathf.RoundToInt(34f * scale)) };
            arrow.normal.textColor = SeatAccent(actor.Seat);
            GUI.Label(arrowBounds, NavigationArrow(-fromTarget), arrow);
        }

        void DrawVipClaim(Vector2 centre, Color accent, float scale)
        {
            if (Event.current.type != EventType.Repaint) return;
            float progress = 1f - vipClaimTime / VipClaimSeconds;
            float pop = Mathf.Sin(Mathf.Clamp01(progress * 2.5f) * Mathf.PI);
            DrawRivalPulse(centre, Vector2.one * (36f + 30f * progress) * scale,
                accent, 1f - progress, 3f * scale);
            Color saved = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - progress) * 4f));
            DrawVipIcon(centre, (33f + 12f * pop) * scale);
            GUI.color = saved;
        }

        // A true ellipse outline: a circle drawn under a vertical squash.
        static void DrawEllipseRing(Vector2 centre, Vector2 size, Color colour, float alpha, float thickness)
        {
            if (size.x <= 1f || size.y <= 1f) return;
            colour.a = alpha;
            Matrix4x4 previous = GUI.matrix;
            float squash = size.y / size.x;
            GUI.matrix = previous * Matrix4x4.TRS(centre, Quaternion.identity, new Vector3(1f, squash, 1f))
                * Matrix4x4.Translate(-centre);
            Rect circle = new Rect(centre.x - size.x * .5f, centre.y - size.x * .5f, size.x, size.x);
            // Keep the stroke visually even after the squash.
            float stroke = Mathf.Max(1f, thickness / Mathf.Max(.2f, squash));
            GUI.DrawTexture(circle, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                colour, stroke, size.x * .5f);
            GUI.matrix = previous;
        }

        static void DrawRivalPulse(Vector2 centre, Vector2 size, Color colour, float alpha, float thickness)
        {
            Rect bounds = new Rect(centre - size * .5f, size);
            colour.a = alpha;
            GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                colour, Mathf.Max(1f, thickness), size.y * .5f);
        }

        // Both seats read GameManager's round clock; draw it once across the split.
        void DrawSharedRoundHUD()
        {
            var session = GameManager.Instance;
            float remaining = session != null ? session.MainTimer : player.SecondsLeft;
            int seconds = Mathf.CeilToInt(remaining);
            string clock = (seconds / 60) + ":" + (seconds % 60).ToString("00");
            float scale = MatchHudScale;
            Rect board = SharedScoreboardRect;
            Rect leftScore = SharedScoreTile(board, 0);
            Rect rightScore = SharedScoreTile(board, 1);
            DrawSharedScore(leftScore, player, 0);
            DrawSharedScore(rightScore, Rival, 1);
            DrawBossMood(leftScore, player);
            DrawBossMood(rightScore, Rival);
            float gap = 6f * scale;
            Rect timer = Rect.MinMaxRect(leftScore.xMax + gap, board.y, rightScore.xMin - gap, board.yMax);
            Color clockFace = seconds <= GameManager.FinalCountdownSeconds ? MenuPresentation.Coral : MenuPresentation.Paper;
            MenuPresentation.Plaque(timer, clockFace, MenuPresentation.Metal, 3f * scale);
            DrawHudLabel(new Rect(timer.x, timer.y + (SharedShaftView ? 2f : 6f) * scale, timer.width, 16f * scale),
                "TIME", tileCaption, MenuPresentation.Ink);
            DrawHudLabel(new Rect(timer.x, timer.y + (SharedShaftView ? 14f : 22f) * scale, timer.width,
                    (SharedShaftView ? 32f : 40f) * scale),
                clock, sharedClock, MenuPresentation.Ink);
            if (session == null) return;
            Rect status = SharedRoundStatusRect;
            float statusWidth = status.width;
            MenuPresentation.HudPlate(status, MenuPresentation.Brass);
            var badge = new Rect(status.x + 4f * scale, status.y + 4f * scale,
                statusWidth * .22f - 4f * scale, status.height - 6f * scale);
            MenuPresentation.Paint(badge, MenuPresentation.Ink);
            DrawHudLabel(badge, "ROUND " + session.RoundNumber + " / " + GameManager.RoundsPerMatch,
                roundStatus, MenuPresentation.Paper);
            DrawHudLabel(new Rect(badge.xMax + 4f * scale, status.y + 2f * scale,
                statusWidth * .36f - 8f * scale, status.height - 2f * scale),
                session.ActiveDimensionName, roundStatus, MenuPresentation.Paper);
            float winsWidth = statusWidth * .21f;
            for (int seat = 0; seat < 2; seat++)
            {
                float x = status.x + statusWidth * .58f + winsWidth * seat;
                Color accent = seat == 0 ? MenuPresentation.Coral : MenuPresentation.Teal;
                DrawHudLabel(new Rect(x, status.y, 26f * scale, status.height), "P" + (seat + 1),
                    roundStatus, accent);
                DrawRoundWinMarkers(new Rect(x + 26f * scale, status.y + 9f * scale,
                    winsWidth - 28f * scale, 9f * scale),
                    seat == 0 ? session.PlayerOneWins : session.PlayerTwoWins, accent, menuColours: true);
            }
        }

        // The Boss's mood for this operator, under the status bar.
        void DrawBossMood(Rect tile, Game actor)
        {
            if (Event.current.type != EventType.Repaint || Finished) return;
            float scale = MatchHudScale;
            float furious = actor.JobSecurity <= 0f ? .5f + .5f * Mathf.Sin(Time.unscaledTime * 10f) : 0f;
            Rect chip = new Rect(tile.x + tile.width * .12f, SharedRoundStatusRect.yMax + 4f * scale,
                tile.width * .76f, BossChipHeight);
            chip.x += Mathf.Sin(Time.unscaledTime * 40f) * 2f * scale * furious;
            MenuPresentation.Card(chip, actor.BossMoodColour, furious > .5f, 2f * scale);
            var style = new GUIStyle(roundStatus) { fontSize = Mathf.Max(1, Mathf.RoundToInt(12f * scale)) };
            MenuPresentation.Label(chip, new GUIContent(actor.BossMoodText), style, MenuPresentation.Ink);
        }

        void DrawSharedScore(Rect plate, Game actor, int seat)
        {
            float scale = MatchHudScale;
            float pulse = actor.HudScorePulse;
            Color accent = SeatAccent(seat);
            MenuPresentation.HudPlate(plate, Color.Lerp(accent, MenuPresentation.Brass, pulse));
            DrawScoreLeadGlow(plate, seat, accent);
            DrawHudLabel(new Rect(plate.x, plate.y + (SharedShaftView ? 2f : 5f) * scale, plate.width, 16f * scale),
                (actor.IsNpc ? "CPU" : "P" + (seat + 1))
                    + (SharedShaftView ? "  ·  F" + CurrentFloorNumber(actor) : " SCORE"), tileCaption, accent);

            Rect number = new Rect(plate.x + 6f * scale, plate.y + (SharedShaftView ? 14f : 19f) * scale,
                plate.width - 12f * scale, (SharedShaftView ? 32f : 47f) * scale);
            var value = new GUIContent(actor.HudScore.ToString());
            sharedScore.fontSize = Mathf.Max(1, Mathf.RoundToInt(((SharedShaftView ? 30f : 40f) + 5f * pulse) * scale));
            float available = Mathf.Clamp01(number.width / Mathf.Max(1f, sharedScore.CalcSize(value).x));
            sharedScore.fontSize = Mathf.Max(1, Mathf.FloorToInt(sharedScore.fontSize * available));
            MenuPresentation.Label(number, value, sharedScore,
                Color.Lerp(MenuPresentation.Paper, MenuPresentation.Brass, pulse));
            if (Running && !Finished && !MenuManager.TutorialActive && leadGlow[seat] > .01f)
            {
                float musicPulse = MusicManager.Instance != null ? MusicManager.Instance.BassPulse : 0f;
                float size = (22f + 4f * musicPulse) * scale;
                Color previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, leadGlow[seat]);
                DrawVipIcon(new Vector2(plate.xMax - 18f * scale, plate.y + 16f * scale), size);
                GUI.color = previous;
            }
        }

        void DrawScoreLeadGlow(Rect plate, int seat, Color accent)
        {
            if (Event.current.type != EventType.Repaint || !Running || Paused || Finished
                || MenuManager.TutorialActive || player.ShiftFinished || leadGlow[seat] <= .001f) return;
            if (leadEdgeTexture == null) leadEdgeTexture = CreateLeadEdgeTexture();
            float musicPulse = MusicManager.Instance != null ? MusicManager.Instance.BassPulse : 0f;
            var session = GameManager.Instance;
            float remaining = session != null ? session.MainTimer : player.SecondsLeft;
            float urgency = remaining > 0f && remaining <= GameManager.FinalCountdownSeconds
                ? GameManager.FinalCountdownBeat(remaining) : 0f;
            float width = plate.width * (.22f + .1f * musicPulse + .05f * urgency);
            Color tint = accent;
            tint.a = leadGlow[seat] * (.48f + .22f * musicPulse + .16f * urgency);
            Color previous = GUI.color;
            GUI.color = MenuPresentation.DisplayColor(tint);
            GUI.DrawTextureWithTexCoords(new Rect(plate.x, plate.y, width, plate.height),
                leadEdgeTexture, new Rect(0f, 0f, 1f, 1f));
            GUI.DrawTextureWithTexCoords(new Rect(plate.xMax - width, plate.y, width, plate.height),
                leadEdgeTexture, new Rect(1f, 0f, -1f, 1f));
            GUI.color = previous;
        }

        void DrawHudLabel(Rect area, string value, GUIStyle style, Color colour)
        {
            int previousSize = style.fontSize;
            style.fontSize = Mathf.Max(1, Mathf.RoundToInt(previousSize * MatchHudScale));
            MenuPresentation.Label(area, new GUIContent(value), style, colour);
            style.fontSize = previousSize;
        }

        void DrawPlayerScreenBorder(Rect view, Color playerColour)
        {
            const float thickness = 3f;
            Color border = new Color(playerColour.r, playerColour.g, playerColour.b, .65f);
            MenuPresentation.Paint(new Rect(view.x, view.y, view.width, thickness), border);
            MenuPresentation.Paint(new Rect(view.x, view.yMax - thickness, view.width, thickness), border);
        }

        void DrawSeatTile(Rect area, string caption, string value, Color valueColour)
        {
            float scale = MatchHudScale;
            MenuPresentation.Paint(new Rect(area.x, area.y + 11f * scale, scale, area.height - 22f * scale),
                MenuPresentation.Ink);
            DrawHudLabel(new Rect(area.x, area.y + 5f * scale, area.width, 18f * scale),
                caption, tileCaption, MenuPresentation.Paper);
            DrawHudLabel(new Rect(area.x, area.y + 21f * scale, area.width, 30f * scale),
                value, tileValue, valueColour);
        }

        void DrawCollisionFeedback(Rect view, Camera camera)
        {
            if (collisionFlash <= 0f || Event.current.type != EventType.Repaint) return;
            Vector3 projected = camera.WorldToScreenPoint(collisionPoint);
            Vector2 point = GuiPoint(projected);
            if (projected.z <= 0f || !view.Contains(point)) return;
            float alpha = collisionFlash / CollisionFlashSeconds;
            float scale = MatchHudScale;
            float size = Mathf.Lerp(20f, bouncerCollision ? 160f : 108f, 1f - alpha) * scale;
            GUI.BeginGroup(view);
            point -= view.position;
            DrawRivalPulse(point, Vector2.one * size, collisionAccent, alpha, 4f * scale);
            DrawRivalPulse(point, Vector2.one * (size * .68f), Gold, alpha * .85f, 2f * scale);
            GUI.EndGroup();
        }

        static readonly Color TheaterBack = new Color32(28, 19, 32, 255);
        static readonly Vector2 PlayerOneStageLight = new Vector2(464f, 411f);
        static readonly Vector2 PlayerTwoStageLight = new Vector2(976f, 411f);

        void DrawResultReveal()
        {
            float time = ResultRevealTime;
            Rect screen = new Rect(0f, 0f, Screen.width, Screen.height);
            const float blackoutEnd = .38f;
            if (time < blackoutEnd)
            {
                MenuPresentation.Paint(screen, new Color(0f, 0f, 0f, Reveal01(time / blackoutEnd)));
                return;
            }

            GameManager session = GameManager.Instance;
            bool matchFinished = session != null && session.MatchFinished;
            int winner = matchFinished ? session.MatchWinner
                : player.Points == Rival.Points ? -1 : player.Points > Rival.Points ? 0 : 1;
            Color winnerColour = winner < 0 ? MenuPresentation.Brass : SeatAccent(winner);
            float scoresIn = Reveal01((time - 4.02f) / .68f);
            float winnerIn = Reveal01((time - WinnerSpotlightAt) / .34f);
            float open = Reveal01((time - .58f) / 1.04f);
            float lamp = Reveal01((time - 1.06f) / .34f) * Mathf.Lerp(1f, .46f, scoresIn);

            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColour = GUI.color;
            Matrix4x4 stageMatrix = previousMatrix * MenuPresentation.Fit(screen, 1440f, 900f);
            try
            {
                MenuPresentation.Paint(screen, TheaterBack);
                GUI.matrix = stageMatrix;
                DrawStageCandidates(time, winner, winnerIn, 1f - scoresIn);

                Vector2 target = SpotlightPosition(time, winner);
                Vector2 glowingCenter = stageMatrix.MultiplyPoint3x4(target);
                Vector2 radii = stageMatrix.MultiplyVector(new Vector3(
                    Mathf.Lerp(winner < 0 ? 370f : 227f, 310f, scoresIn), 203f, 0f));
                GUI.matrix = previousMatrix;
                DrawTheaterLighting(screen, glowingCenter, radii, open, lamp,
                    Mathf.Lerp(.94f, .19f, scoresIn), winnerColour);

                GUI.matrix = stageMatrix;
                float suspense = Reveal01((time - 1.70f) / .38f)
                    * (1f - Reveal01((time - 3.08f) / .32f));
                DrawResultLabel(new Rect(220, 139, 1000, 55), "AND THE WINNER IS…", resultTitle,
                    suspense, MenuPresentation.Brass);

                // The promotion story: the match winner is promoted, the loser fired.
                string winnerName = winner == 1 && Rival.IsNpc ? "THE CPU" : "PLAYER " + (winner + 1);
                string headline = winner < 0 ? matchFinished ? "MATCH TIED" : "IT’S A DRAW"
                    : winnerName + (matchFinished ? " IS PROMOTED!" : " WINS THE ROUND");
                var headlineStyle = new GUIStyle(resultWinner);
                var headlineContent = new GUIContent(headline);
                while (headlineStyle.fontSize > 24 && headlineStyle.CalcSize(headlineContent).x > 1080f)
                    headlineStyle.fontSize -= 2;
                DrawResultLabel(new Rect(150, 142, 1140, 86), headline, headlineStyle,
                    winnerIn, winnerColour);
                if (scoresIn > 0f)
                    DrawResultSummary(session, matchFinished, winner, time, scoresIn);

                GUI.matrix = previousMatrix;
                float stageFade = 1f - Reveal01((time - blackoutEnd) / .24f);
                if (stageFade > 0f)
                    MenuPresentation.Paint(screen, new Color(0f, 0f, 0f, stageFade));
            }
            finally
            {
                GUI.matrix = previousMatrix;
                GUI.color = previousColour;
            }
        }

        static Vector2 SpotlightPosition(float time, int winner)
        {
            Vector2 start = new Vector2(720f, 407f);
            Vector2 left = PlayerOneStageLight;
            Vector2 right = PlayerTwoStageLight;
            Vector2 mid = new Vector2(690f, 454f);
            Vector2 target = winner < 0 ? start : winner == 0 ? left : right;
            if (time < 1.60f) return Vector2.Lerp(start, left, Reveal01((time - 1.05f) / .55f));
            if (time < 2.42f) return Vector2.Lerp(left, right, Reveal01((time - 1.60f) / .82f));
            if (time < 2.92f) return Vector2.Lerp(right, mid, Reveal01((time - 2.42f) / .50f));
            return Vector2.Lerp(mid, target, Reveal01((time - 2.92f) / (WinnerSpotlightAt - 2.92f)));
        }

        void DrawStageCandidates(float time, int winner, float winnerIn, float alpha)
        {
            if (alpha <= 0f) return;
            StageFill(new Rect(134, 543, 1172, 48), new Color32(67, 31, 47, 255), alpha);
            StageFill(new Rect(134, 543, 1172, 2), new Color32(151, 89, 58, 255), alpha);
            StageFill(new Rect(160, 592, 1120, 14), new Color32(41, 21, 36, 255), alpha);
            DrawStageElevator(PlayerOneStageLight.x, 0, winner == 0 ? winnerIn : 0f, alpha, time);
            DrawStageElevator(PlayerTwoStageLight.x, 1, winner == 1 ? winnerIn : 0f, alpha, time);
        }

        void DrawStageElevator(float x, int seat, float opening, float alpha, float time)
        {
            Color trim = SeatAccent(seat);
            Rect car = new Rect(x - 83, 323, 166, 163);
            StageFill(new Rect(car.x - 11, car.y - 9, car.width + 22, car.height + 17),
                new Color32(32, 25, 42, 255), alpha);
            StageFill(car, trim, alpha);
            Rect cabin = new Rect(car.x + 8, car.y + 14, car.width - 16, car.height - 21);
            StageFill(cabin, Color.Lerp(new Color32(73, 61, 84, 255), MenuPresentation.Brass, opening), alpha);
            float doorWidth = Mathf.Lerp(cabin.width * .5f - 1f, cabin.width * .17f, opening);
            Color door = Color.Lerp(MenuPresentation.Wall, trim, .28f);
            StageFill(new Rect(cabin.x, cabin.y, doorWidth, cabin.height), door, alpha);
            StageFill(new Rect(cabin.xMax - doorWidth, cabin.y, doorWidth, cabin.height), door, alpha);
            StageFill(new Rect(x - 29, car.y - 20, 58, 23), TheaterBack, alpha);
            StageFill(new Rect(x - 6, car.y - 11, 12, 5), trim, alpha);
            DrawResultLabel(new Rect(x - 155f, 494f, 310f, 38f), "PLAYER " + (seat + 1),
                resultTitle, alpha, trim);
            if (opening <= 0f) return;
            DrawStageSparkle(new Vector2(x, cabin.center.y), time, opening * alpha);
        }

        static void DrawStageSparkle(Vector2 center, float time, float alpha)
        {
            float length = 18f + 7f * Mathf.Sin(Mathf.PI * Reveal01((time - WinnerSpotlightAt) / .55f));
            StageFill(new Rect(center.x - length, center.y - 2f, length * 2f, 4f),
                MenuPresentation.Paper, alpha);
            StageFill(new Rect(center.x - 2f, center.y - length, 4f, length * 2f),
                MenuPresentation.Paper, alpha);
        }

        static void StageFill(Rect area, Color colour, float alpha)
        {
            colour.a *= alpha;
            MenuPresentation.Paint(area, colour);
        }

        void DrawTheaterLighting(Rect screen, Vector2 center, Vector2 radii,
            float open, float lamp, float darkness, Color accent)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (resultTheaterMaterial == null)
            {
                Shader shader = Resources.Load<Shader>("ResultTheater");
                if (shader != null && shader.isSupported)
                    resultTheaterMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (resultTheaterMaterial == null)
            {
                // Keep the stage usable on a graphics backend without the theater shader.
                float curtain = screen.width * Mathf.Lerp(.5f, .084f, open);
                Color red = new Color32(109, 25, 49, 255);
                MenuPresentation.Paint(new Rect(0f, 0f, curtain, screen.height), red);
                MenuPresentation.Paint(new Rect(screen.xMax - curtain, 0f, curtain, screen.height), red);
                return;
            }

            resultTheaterMaterial.SetVector("_Theater", new Vector4(open, lamp, darkness, 1f));
            resultTheaterMaterial.SetVector("_Focus", new Vector4(center.x / screen.width, center.y / screen.height,
                radii.x / screen.width, radii.y / screen.height));
            resultTheaterMaterial.SetColor("_Accent", accent);
            Graphics.DrawTexture(screen, Texture2D.whiteTexture, resultTheaterMaterial);
        }

        // Count-up state for the score cards; reset whenever a new reveal starts.
        int resultTickBucket = -1;
        bool resultCountChimed;
        const float ResultCountStart = 4.1f, ResultCountSeconds = 1.15f;

        void DrawResultSummary(GameManager session, bool matchFinished, int winner, float time, float reveal)
        {
            if (time < ResultCountStart) { resultTickBucket = -1; resultCountChimed = false; }
            int dimension = session != null ? session.ActiveDimension : 0;
            Color worldColour = ResultWorldColour(dimension);
            // Round and world as one card in the title-button style.
            string header = "ROUND " + (session != null ? session.RoundNumber : 1) + "  ·  "
                + (session != null ? session.ActiveDimensionName : "OFFICE");
            var headerStyle = new GUIStyle(resultTitle) { fontSize = 20 };
            float headerWidth = headerStyle.CalcSize(new GUIContent(header)).x + 56f;
            Rect chip = new Rect(720f - headerWidth * .5f, 92, headerWidth, 42);
            Color previousHeader = GUI.color;
            GUI.color = new Color(previousHeader.r, previousHeader.g, previousHeader.b, previousHeader.a * reveal);
            MenuPresentation.Card(chip, worldColour, false, 5f);
            GUI.color = previousHeader;
            DrawResultLabel(chip, header, headerStyle, reveal, MenuPresentation.Ink);

            if (winner >= 0) DrawResultConfetti(time, SeatAccent(winner));

            float count = Reveal01((time - ResultCountStart) / ResultCountSeconds);
            TickResultCount(count, winner);
            DrawRevealScoreCard(new Rect(220, 292, 488, 300), "PLAYER 1", player, player.Points,
                session != null ? session.PlayerOneWins : 0, MenuPresentation.Coral, winner == 0, winner >= 0 && winner != 0,
                reveal, count, time, matchFinished);
            DrawRevealScoreCard(new Rect(732, 292, 488, 300), Rival.IsNpc ? "CPU" : "PLAYER 2", Rival, Rival.Points,
                session != null ? session.PlayerTwoWins : 0, MenuPresentation.Teal, winner == 1, winner >= 0 && winner != 1,
                reveal, count, time, matchFinished);
            // Drawn after the cards so the lifted winner card never covers it.
            DrawResultMargin(winner, time, reveal);

            if (time < ResultRevealInputAt) return;
            float actionsIn = Reveal01((time - ResultRevealInputAt) / .35f);
            int nextDimension = session == null ? (dimension + 1) % ElevatorRound.Dimensions
                : matchFinished ? session.FirstEnabledDimension : session.NextDimensionIndex;
            Color nextColour = ResultWorldColour(nextDimension);
            Rect panel = new Rect(220, 612 + 18f * (1f - actionsIn), 1000, 104);
            StageFrame(panel, nextColour, new Color32(52, 38, 58, 255), actionsIn);
            // World swatch: a little framed window in the next world's colour.
            Rect swatch = new Rect(panel.x + 30, panel.y + 22, 60, 60);
            StageFill(swatch, MenuPresentation.Ink, actionsIn);
            StageFill(new Rect(swatch.x + 5, swatch.y + 5, 50, 50), nextColour, actionsIn);
            StageFill(new Rect(swatch.x + 5, swatch.y + 5, 50, 16), new Color(1, 1, 1, .25f), actionsIn);
            StageFill(new Rect(swatch.center.x - 1, swatch.y + 5, 2, 50), MenuPresentation.Ink, actionsIn);
            DrawResultLabel(new Rect(panel.x + 110, panel.y + 20, 420, 24),
                matchFinished ? "REMATCH STARTS IN" : "NEXT WORLD", resultSmall, actionsIn, MenuPresentation.Paper);
            DrawResultLabel(new Rect(panel.x + 110, panel.y + 44, 420, 44),
                GameManager.DimensionDisplayName(nextDimension), resultWorld, actionsIn, nextColour);

            if (matchFinished)
            {
                DrawFinalResultActionButton(new Rect(220, 746, 306, 64), "PLAY AGAIN", MenuPresentation.Teal, 0);
                DrawFinalResultActionButton(new Rect(557, 746, 306, 64), "RETURN TO LOBBY", MenuPresentation.Coral, 1);
                DrawFinalResultActionButton(new Rect(894, 746, 306, 64), "RETURN TO MAIN MENU", MenuPresentation.Brass, 2);
                return;
            }

            Rect button = new Rect(832, panel.y + 20, 364, 64);
            bool hovered = button.Contains(Event.current.mousePosition);
            Matrix4x4 beforeButton = GUI.matrix;
            // A gentle breathing pulse invites the next round.
            float breathe = 1f + .025f * Mathf.Sin(time * 4.2f);
            GUIUtility.ScaleAroundPivot(Vector2.one * breathe, GUI.matrix.MultiplyPoint3x4(button.center));
            MenuPresentation.Paint(new Rect(button.x, button.y + 5, button.width, button.height), new Color(0, 0, 0, .4f));
            MenuPresentation.Paint(button, hovered ? Color.Lerp(MenuPresentation.Teal, MenuPresentation.Paper, .2f) : MenuPresentation.Teal);
            MenuPresentation.Paint(new Rect(button.x, button.y, button.width, 5), new Color(1, 1, 1, .25f));
            GUI.Label(new Rect(button.x + 24, button.y, button.width - 116, button.height), "NEXT ROUND  ›", resultAction);
            var key = new Rect(button.xMax - 76, button.y + 15, 56, 34);
            MenuPresentation.Paint(key, new Color(0, 0, 0, .2f));
            MenuPresentation.Paint(new Rect(key.x + 1, key.y + 1, key.width - 2, key.height - 2), new Color(1, 1, 1, .2f));
            GUI.Label(key, ResultConfirmHint, resultKey);
            GUI.matrix = beforeButton;
            if (GUI.Button(button, GUIContent.none, GUIStyle.none)) ContinueMatch();
        }

        // Ticks while the scores count up, then a coin chime when they land.
        void TickResultCount(float count, int winner)
        {
            if (Event.current.type != EventType.Repaint || count <= 0f) return;
            int bucket = Mathf.FloorToInt(count * 14f);
            if (count < 1f && bucket != resultTickBucket)
            {
                resultTickBucket = bucket;
                SfxManager.Instance?.PlayWorldSelectionTick(count);
            }
            if (count >= 1f && !resultCountChimed)
            {
                resultCountChimed = true;
                if (winner >= 0) SfxManager.Instance?.PlayComboCoin(5, .7f);
            }
        }

        // "WON BY 120" pill under the headline.
        void DrawResultMargin(int winner, float time, float reveal)
        {
            float shown = Mathf.Min(reveal, Reveal01((time - WinnerSpotlightAt - .25f) / .3f));
            if (shown <= 0f) return;
            int margin = Mathf.Abs(player.Points - Rival.Points);
            string text = winner < 0 ? "EVEN SCORES" : "WON BY " + margin;
            Color accent = winner < 0 ? MenuPresentation.Brass : SeatAccent(winner);
            Rect pill = new Rect(610, 232, 220, 34);
            StageFrame(pill, accent, new Color32(52, 38, 58, 255), shown);
            DrawResultLabel(pill, text, resultTitle, shown, MenuPresentation.Paper);
        }

        // Paper confetti in the winner's colours, drifting down over the stage.
        void DrawResultConfetti(float time, Color accent)
        {
            float age = time - WinnerSpotlightAt;
            if (age <= 0f || Event.current.type != EventType.Repaint) return;
            Color[] colours = { accent, MenuPresentation.Brass, MenuPresentation.Paper, Color.Lerp(accent, MenuPresentation.Paper, .5f) };
            for (int i = 0; i < 70; i++)
            {
                float a = Hash(i * 3 + 1), b = Hash(i * 7 + 2), c = Hash(i * 11 + 5);
                float start = a * 1.4f;
                float t = age - start;
                if (t <= 0f) continue;
                float speed = 110f + 150f * b;
                float y = -30f + Mathf.Repeat(t * speed, 960f);
                float x = 150f + c * 1140f + Mathf.Sin(t * (1.4f + b) + i) * 28f;
                float flip = Mathf.Abs(Mathf.Cos(t * (5f + 4f * c) + i));
                // Fade in over the burst and settle to a soft drift behind the cards.
                float alpha = Mathf.Clamp01(t * 3f) * (age < 3f ? 1f : .45f);
                StageFill(new Rect(x, y, 6f + 7f * flip, 12f), colours[i % colours.Length], alpha);
            }
        }

        static float Hash(int n) => Mathf.Repeat(Mathf.Sin(n * 12.9898f) * 43758.5453f, 1f);

        void UpdateResultActionNavigation(float horizontal)
        {
            bool moving = Mathf.Abs(horizontal) >= .55f;
            if (!moving)
            {
                resultActionMoveHeld = false;
                resultActionMoveRepeatTimer = 0f;
                return;
            }

            if (!resultActionMoveHeld || resultActionMoveRepeatTimer <= 0f)
            {
                int direction = horizontal > 0f ? 1 : -1;
                resultActionSelection = (resultActionSelection + direction + 3) % 3;
                resultActionMoveRepeatTimer = resultActionMoveHeld ? .16f : .32f;
            }
            else
            {
                resultActionMoveRepeatTimer -= Time.unscaledDeltaTime;
            }
            resultActionMoveHeld = true;
        }

        void DrawFinalResultActionButton(Rect button, string label, Color accent, int action)
        {
            bool hovered = button.Contains(Event.current.mousePosition);
            if (hovered) resultActionSelection = action;
            bool selected = resultActionSelection == action || hovered;
            MenuPresentation.Paint(new Rect(button.x, button.y + 4, button.width, button.height), new Color(0, 0, 0, .4f));
            if (selected)
                MenuPresentation.Paint(new Rect(button.x - 3, button.y - 3, button.width + 6, button.height + 6), MenuPresentation.Paper);
            MenuPresentation.Paint(button, selected ? Color.Lerp(accent, MenuPresentation.Paper, .18f) : accent);
            GUI.Label(new Rect(button.x + 8, button.y, button.width - 76, button.height), label, resultAction);
            if (selected)
            {
                Rect key = new Rect(button.xMax - 64, button.y + 15, 54, 34);
                MenuPresentation.Paint(key, new Color(0, 0, 0, .13f));
                MenuPresentation.Paint(new Rect(key.x + 1, key.y + 1, key.width - 2, key.height - 2),
                    new Color(1, 1, 1, .24f));
                GUI.Label(key, ResultConfirmHint, resultKey);
            }
            if (GUI.Button(button, GUIContent.none, GUIStyle.none)) ActivateResultAction(action);
        }

        static string ResultConfirmHint => MenuManager.KeyboardHintsEnabled ? "C / ." : "A";

        void ActivateResultAction(int action)
        {
            if (action == 0) ContinueMatch();
            else if (action == 1) MenuManager.ReturnToLobby();
            else MenuManager.ReturnToMainMenu();
        }

        static Color ResultWorldColour(int dimension) => dimension == 1 ? new Color32(236, 118, 188, 255)
            : dimension == 2 ? new Color32(48, 196, 210, 255)
            : dimension == 3 ? new Color32(145, 204, 144, 255)
            : dimension == 4 ? new Color32(174, 143, 242, 255) : new Color32(130, 165, 214, 255);

        void DrawRevealScoreCard(Rect area, string name, Game actor, int points, int wins, Color accent,
            bool winner, bool loser, float reveal, float count, float time, bool matchFinished = false)
        {
            if (reveal <= 0f) return;
            area.y += Mathf.Lerp(26f, 0f, reveal);
            Matrix4x4 beforeCard = GUI.matrix;
            if (winner)
            {
                // The winning card rises a little and breathes with a glowing frame.
                area.y -= 10f * reveal;
                GUIUtility.ScaleAroundPivot(Vector2.one * Mathf.Lerp(1f, 1.035f, reveal),
                    GUI.matrix.MultiplyPoint3x4(area.center));
                float glow = .35f + .25f * Mathf.Sin(time * 3.4f);
                for (int ring = 3; ring >= 1; ring--)
                    StageFill(new Rect(area.x - ring * 5, area.y - ring * 5, area.width + ring * 10, area.height + ring * 10),
                        new Color(accent.r, accent.g, accent.b, glow / (ring + 1)), reveal);
            }
            StageFrame(area, winner ? accent : Color.Lerp(MenuPresentation.Wall, accent, .45f),
                new Color32(56, 41, 60, 255), reveal);

            DrawResultLabel(new Rect(area.x + 26, area.y + 22, area.width - 170, 30), name, resultName, reveal, accent);
            if (winner)
            {
                Rect badge = new Rect(area.xMax - 132, area.y + 20, 106, 30);
                StageFill(badge, accent, reveal);
                DrawCrown(new Vector2(badge.x + 18, badge.center.y), MenuPresentation.Paper, reveal);
                DrawResultLabel(new Rect(badge.x + 22, badge.y, badge.width - 22, badge.height),
                    matchFinished ? "PROMOTED" : "WINNER", resultWinBadge, reveal, MenuPresentation.Paper);
            }

            // Score counts up, then punches once as it lands.
            int shownPoints = Mathf.RoundToInt(Mathf.Lerp(0f, points, count));
            float landed = Mathf.Clamp01((time - ResultCountStart - ResultCountSeconds) / .25f);
            float punch = landed > 0f && landed < 1f ? Mathf.Sin(landed * Mathf.PI) * .12f : 0f;
            Rect pointsRect = new Rect(area.x + 24, area.y + 60, area.width - 48, 100);
            Matrix4x4 beforePoints = GUI.matrix;
            GUIUtility.ScaleAroundPivot(Vector2.one * (1f + punch),
                GUI.matrix.MultiplyPoint3x4(new Vector2(pointsRect.x + 80f, pointsRect.center.y)));
            DrawResultLabel(pointsRect, shownPoints.ToString(), resultPoints, reveal,
                winner ? MenuPresentation.Paper : Color.Lerp(MenuPresentation.Paper, MenuPresentation.Wall, .25f));
            GUI.matrix = beforePoints;
            DrawResultLabel(new Rect(area.x + 28, area.y + 158, area.width - 56, 20),
                "DELIVERY SCORE", resultSmall, reveal, MenuPresentation.Paper);

            // Round stats.
            ElevatorRound stats = actor != null ? actor.MatchRound : null;
            string[] captions = { "DELIVERED", "ON TIME", "MISSED" };
            int[] values = { stats?.Delivered ?? 0, stats?.Happy ?? 0, stats?.Missed ?? 0 };
            float chipWidth = (area.width - 52f - 2 * 10f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                Rect stat = new Rect(area.x + 26 + i * (chipWidth + 10f), area.y + 186, chipWidth, 52);
                StageFill(stat, new Color(1f, 1f, 1f, .06f), reveal);
                DrawResultLabel(new Rect(stat.x + 12, stat.y + 4, stat.width - 16, 26),
                    Mathf.RoundToInt(values[i] * count).ToString(), resultName, reveal, MenuPresentation.Paper);
                DrawResultLabel(new Rect(stat.x + 12, stat.y + 30, stat.width - 16, 16), captions[i], resultSmall, reveal,
                    Color.Lerp(MenuPresentation.Paper, MenuPresentation.Wall, .35f));
            }

            StageFill(new Rect(area.x + 26, area.y + 252, area.width - 52, 1), new Color(1, 1, 1, .1f), reveal);
            DrawResultLabel(new Rect(area.x + 28, area.y + 262, 220, 24),
                "ROUND WINS · FIRST TO " + GameManager.RoundsToWin, resultSmall, reveal, MenuPresentation.Paper);
            // The marker just won pops in after the count lands.
            Rect markers = new Rect(area.xMax - 112, area.y + 260, 86, 26);
            int settledWins = winner && landed < 1f ? Mathf.Max(0, wins - 1) : wins;
            DrawRoundWinMarkers(markers, settledWins, accent, reveal, true);
            if (winner && wins > 0 && landed > 0f)
            {
                int target = GameManager.RoundsToWin;
                float gap = markers.height * .4f;
                float size = Mathf.Min(markers.height, (markers.width - gap * (target - 1)) / target);
                float x0 = markers.center.x - (target * size + (target - 1) * gap) * .5f;
                int index = Mathf.Clamp(wins - 1, 0, target - 1);
                float pop = 1f + .6f * Mathf.Sin(Mathf.Clamp01(landed) * Mathf.PI) * (1f - landed);
                float s2 = size * pop;
                Rect earned = new Rect(x0 + index * (size + gap) + size * .5f - s2 * .5f, markers.y + size * .5f - s2 * .5f, s2, s2);
                StageFill(earned, MenuPresentation.DisplayColor(accent), reveal);
            }

            // The other card steps back a little so the winner reads first.
            if (loser) StageFill(new Rect(area.x - 2, area.y - 2, area.width + 4, area.height + 4),
                new Color(.06f, .04f, .08f, .32f), reveal);
            // Losing the match: a FIRED! stamp slams onto the card after the count.
            if (loser && matchFinished && landed > 0f)
            {
                float slam = Mathf.Clamp01(landed * 1.4f);
                Vector2 at = new Vector2(area.center.x + 40f, area.y + 110f);
                Matrix4x4 beforeStamp = GUI.matrix;
                GUI.matrix = beforeStamp * Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, -12f),
                    Vector3.one * Mathf.Lerp(1.8f, 1f, slam)) * Matrix4x4.Translate(-at);
                Rect stamp = new Rect(at.x - 120f, at.y - 40f, 240f, 80f);
                StageFill(stamp, MenuPresentation.Coral, slam);
                StageFill(new Rect(stamp.x + 7f, stamp.y + 7f, stamp.width - 14f, stamp.height - 14f), MenuPresentation.Paper, slam);
                DrawResultLabel(stamp, "FIRED!", resultWinner, slam, MenuPresentation.Coral);
                GUI.matrix = beforeStamp;
            }
            GUI.matrix = beforeCard;
        }

        // The shared panel frame (see MenuPresentation.Card) for dark stage panels:
        // a drop shadow, a coloured frame, a dark face and corner rivets.
        static void StageFrame(Rect area, Color accent, Color face, float alpha)
        {
            Color edge = Color.Lerp(accent, MenuPresentation.Ink, .45f);
            StageFill(new Rect(area.x, area.y + 6f, area.width, area.height), edge, alpha);
            StageFill(area, accent, alpha);
            float inset = Mathf.Clamp(Mathf.Min(area.width, area.height) * .05f, 3f, 6f);
            StageFill(new Rect(area.x + inset, area.y + inset, area.width - inset * 2f, area.height - inset * 2f), face, alpha);
            if (area.width < 90f || area.height < 44f) return;
            Color previous = GUI.color;
            GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * alpha);
            MenuPresentation.Fasteners(area, Color.Lerp(accent, MenuPresentation.Paper, .25f));
            GUI.color = previous;
        }

        // A tiny three-point crown for the winner badge.
        static void DrawCrown(Vector2 centre, Color colour, float alpha)
        {
            StageFill(new Rect(centre.x - 9, centre.y + 1, 18, 6), colour, alpha);
            StageFill(new Rect(centre.x - 9, centre.y - 6, 4, 8), colour, alpha);
            StageFill(new Rect(centre.x - 2, centre.y - 8, 4, 10), colour, alpha);
            StageFill(new Rect(centre.x + 5, centre.y - 6, 4, 8), colour, alpha);
        }

        void DrawRoundWinMarkers(Rect area, int wins, Color accent, float alpha = 1f, bool menuColours = false)
        {
            int target = GameManager.RoundsToWin;
            wins = Mathf.Clamp(wins, 0, target);
            float gap = area.height * .4f;
            float size = Mathf.Min(area.height, (area.width - gap * (target - 1)) / target);
            float x = area.center.x - (target * size + (target - 1) * gap) * .5f;
            for (int i = 0; i < target; i++)
            {
                var marker = new Rect(x + i * (size + gap), area.y, size, size);
                Color colour = i < wins ? accent : new Color(.28f, .34f, .43f);
                Color face = new Color(colour.r, colour.g, colour.b, alpha);
                Color inset = new Color(18f / 255f, 24f / 255f, 36f / 255f, alpha);
                if (menuColours)
                {
                    face = MenuPresentation.DisplayColor(face);
                    inset = MenuPresentation.DisplayColor(new Color(62f / 255f, 46f / 255f, 65f / 255f, alpha));
                }
                Fill(marker, face);
                if (i >= wins)
                    Fill(new Rect(marker.x + 2, marker.y + 2, marker.width - 4, marker.height - 4), inset);
            }
        }

        void DrawResultLabel(Rect area, string value, GUIStyle style, float reveal, Color colour)
        {
            DrawRevealLabel(area, value, style, reveal, MenuPresentation.DisplayColor(colour));
        }

        void DrawRevealLabel(Rect area, string value, GUIStyle style, float reveal, Color colour)
        {
            if (reveal <= 0f) return;
            area.y += Mathf.Lerp(14f, 0f, reveal);
            Color previous = GUI.color;
            GUI.color = new Color(colour.r, colour.g, colour.b, colour.a * reveal);
            GUI.Label(area, value, style);
            GUI.color = previous;
        }

        static float Reveal01(float value)
            => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value));

        void DrawPauseOverlay()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .78f));
            float width = Mathf.Min(620, Screen.width - 32), height = Mathf.Min(310, Screen.height - 32);
            var box = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
            Fill(box, Ink);
            GUI.Label(new Rect(box.x + 20, box.y + 20, width - 40, 40), "BOTH ELEVATORS PAUSED", centred);
            GUI.Label(new Rect(box.x + 24, box.y + 72, width - 48, height - 130),
                "Both elevators are paused.\n\nResume when you're ready.", text);
            var lobbyButton = new Rect(box.x + 24, box.yMax - 94, (width - 60) * .5f, 34);
            var menuButton = new Rect(lobbyButton.xMax + 12, lobbyButton.y, lobbyButton.width, 34);
            if (MenuManager.PauseSelection == 1)
                Fill(new Rect(lobbyButton.x - 3, lobbyButton.y - 3, lobbyButton.width + 6, lobbyButton.height + 6), Color.white);
            if (MenuManager.PauseSelection == 2)
                Fill(new Rect(menuButton.x - 3, menuButton.y - 3, menuButton.width + 6, menuButton.height + 6), Color.white);
            Fill(lobbyButton, Coral);
            Fill(menuButton, Gold);
            if (GUI.Button(lobbyButton, "BACK TO LOBBY")) MenuManager.ReturnToLobby();
            if (GUI.Button(menuButton, "MAIN MENU")) MenuManager.ReturnToMainMenu();
            var resumeButton = new Rect(box.x + 24, box.yMax - 52, width - 48, 34);
            if (MenuManager.PauseSelection == 0)
                Fill(new Rect(resumeButton.x - 3, resumeButton.y - 3, resumeButton.width + 6, resumeButton.height + 6), Color.white);
            Fill(resumeButton, Teal);
            if (GUI.Button(resumeButton, "RESUME BOTH")) TogglePause();
        }
    }
}
