using System.Collections.Generic;
using UnityEngine;
using CrazyElevator.Shared;
using ElevatorMatchType = CrazyElevator.Match.ElevatorMatch;

namespace CrazyElevator.Managers
{
    // Logical floor stays simple. The route network is:
    //   - two full-height centre shafts,
    //   - a horizontal rail on every floor (hold A/D at a floor to ride it),
    //   - short side tracks left and right that end after a few floors,
    //   - teleport gates on some floor rails (the big number is the destination).
    // WorldBandShaftBuilder bakes the visuals from the same tables below.
    public sealed partial class ElevatorManager
    {
        public struct SideTrack
        {
            public float X;
            public int Bottom, Top;
            public SideTrack(float x, int bottom, int top) { X = x; Bottom = bottom; Top = top; }
        }

        public struct TeleportGate
        {
            public float X;
            public int Floor, Target;
            public TeleportGate(float x, int floor, int target) { X = x; Floor = floor; Target = target; }
        }

        const string CrazyRouteMapName = "Crazy vertical route map";
        public const string TeleportGateRootName = "Teleport Gates";
        // A late turn press still catches a floor / track the car only just passed.
        const float RailCatchGrace = .15f;
        const float TrackCatchGrace = .6f;
        const float RailSettleSpeed = 4.5f;
        const float TrackGlideSpeed = 14f;
        const float ShaftAlignReach = 1.35f;
        // Floor rails span the whole building, both wings included.
        public const float GroundTrackSpan = 22f;
        const float SoloShaftOffset = 3.4f;
        const float TeleportCooldownSeconds = .6f;

        // Side track columns (offset from the shaft centre) and where their first
        // segment starts. Shorter gaps keep each compact world full of route choices.
        const int SideTrackLength = 3;
        const int SideTrackPeriod = 4;
        static readonly float[] SideTrackOffsets = { -19f, -10f, 10f, 19f };
        static readonly int[] SideTrackStarts = { 0, 2, 1, 3 };
        public static readonly SideTrack[] SideTracks = BuildSideTracks();

        // Put gates beyond the final stops so a rider can be reached without
        // accidentally warping. Each world has an up and a down shortcut.
        const float WarpRailOffset = GroundTrackSpan - .8f;
        public static readonly TeleportGate[] TeleportGates =
        {
            Gate(-WarpRailOffset, 1, 3), Gate(WarpRailOffset, 3, 0),
            Gate(-WarpRailOffset, 7, 9), Gate(WarpRailOffset, 9, 6),
            Gate(WarpRailOffset, 13, 15), Gate(-WarpRailOffset, 15, 12),
            Gate(-WarpRailOffset, 19, 21), Gate(WarpRailOffset, 21, 18),
            Gate(-WarpRailOffset, 25, 27), Gate(WarpRailOffset, 27, 24)
        };

        Transform crazyRouteMap;
        int routeLineMinFloor = int.MinValue, routeLineMaxFloor = int.MinValue;
        Transform[] teleportGateViews;
        float routeBoostPulse;
        float routeLateralX;
        bool routeLateralReady;
        bool railRiding;
        int railFloor;
        // Rail speed uses the same floors/s, cruise and boost as vertical travel.
        float railVelocity;
        int railDirection = 1;
        // The next turn the player asked for: onto a rail (A/D) or a track (W/S).
        int pendingRailDirection, pendingTrackDirection;
        int lastRouteHorizontal, lastRouteVertical;
        // Which axis the player pressed most recently. With a diagonal held
        // (e.g. W+A) only that axis queues turns, so the car stops zig-zagging.
        bool routeHorizontalPrimary;
        bool laneSwitchHeld;
        // The rail / track just left can't be re-caught, so a held diagonal climbs like stairs.
        int railCatchBlockFloor = -1;
        float trackCatchBlockX = float.NaN;
        float routeSteer;
        bool railBoost;
        float teleportCooldown;
        const float WarpFxSeconds = .65f;
        float warpFxStarted = float.NegativeInfinity;
        Vector3 warpFxEntrance, warpFxExit;
        float cameraFollowBlend;
        Vector2 cameraFraming;
        Vector2 cameraFramingVelocity;
        Vector2 cameraLookAhead;
        Vector2 cameraRivalOffset;
        float cameraPullback;
        Vector2 cameraImpactDirection;
        float cameraImpactTime;
        int cameraFramingFrame = -10;
        const float CameraFollowSmoothTime = .22f;
        const float CameraVerticalDeadZone = .35f;
        const float StopCameraHeight = 12f;
        const float StopCameraDepth = -40f;
        const float StopCameraFieldOfView = 68f;
        bool UsesShaftOverview => round != null && round.ActiveDimension >= 0
            && (!MenuManager.TutorialActive || Match != null && Match.SharedShaftView);

        static Bounds ShaftCameraBounds
        {
            get
            {
                float top = (ElevatorRound.Floors - 1) * ShaftFloorHeight + StopCameraHeight + 2f;
                return new Bounds(new Vector3(ElevatorMatchType.ShaftCenterX, top * .5f, -5f),
                    new Vector3(GroundTrackSpan * 2f + 24f, top, 86f));
            }
        }

        static TeleportGate Gate(float offset, int floor, int target) =>
            new TeleportGate(ElevatorMatchType.ShaftCenterX + offset, floor, target);

        static SideTrack[] BuildSideTracks()
        {
            var tracks = new List<SideTrack>();
            int topFloor = ElevatorRound.Floors - 1;
            for (int column = 0; column < SideTrackOffsets.Length; column++)
            {
                float x = ElevatorMatchType.ShaftCenterX + SideTrackOffsets[column];
                for (int start = SideTrackStarts[column]; start < topFloor; start += SideTrackPeriod)
                {
                    int top = Mathf.Min(start + SideTrackLength, topFloor);
                    if (top - start >= 2) tracks.Add(new SideTrack(x, start, top));
                }
            }
            return tracks.ToArray();
        }

        public static bool SideTrackEnabledInRound(int trackIndex, int roundNumber)
        {
            return trackIndex >= 0 && trackIndex < SideTracks.Length && roundNumber >= 1;
        }

        static float SideTrackCurveOffset(int dimension, int trackIndex, float floor)
        {
            if (dimension <= 0) return 0f;

            // The wave passes through every landing, keeping the floor stops
            // aligned while giving each world a different route shape.
            float phase = Mathf.PI * floor;
            float wave = Mathf.Sin(phase);
            float shape = dimension switch
            {
                1 => wave, // Candy: broad, alternating taffy bends.
                2 => .72f * wave + .28f * Mathf.Sin(phase * 3f), // Water: a faster current ripple.
                3 => .76f * wave + .24f * Mathf.Sin(phase * 2f), // Forest: loose vine-like sweeps.
                _ => .68f * wave + .32f * Mathf.Sin(phase * 3f) // Space: tighter orbital arcs.
            };
            float direction = trackIndex % 2 == 0 ? 1f : -1f;
            return direction * shape * 1.8f;
        }

        float SideTrackXAt(int trackIndex, SideTrack track, float floor)
            => track.X + SideTrackCurveOffset(round != null ? round.ActiveDimension : 0, trackIndex, floor);

        public static bool TeleportersEnabledInRound(int roundNumber) => roundNumber >= 1;

        public float RouteLateralX => routeLateralReady ? routeLateralX : DefaultRouteLateralX;
        float DefaultRouteLateralX => Match != null
            ? Match.LaneX(this)
            : ElevatorMatchType.ShaftCenterX - SoloShaftOffset;
        float LeftShaftX => Match != null
            ? Match.ShaftX(0)
            : ElevatorMatchType.ShaftCenterX - SoloShaftOffset;
        float RightShaftX => Match != null
            ? Match.ShaftX(1)
            : ElevatorMatchType.ShaftCenterX + SoloShaftOffset;
        float GroundLeftX => ElevatorMatchType.ShaftCenterX - GroundTrackSpan;
        float GroundRightX => ElevatorMatchType.ShaftCenterX + GroundTrackSpan;

        public bool OnFloorRail => phase == Phase.Moving && railRiding;
        public bool OnMainVerticalTrack => MovingInShaft && !railRiding && OnMainShaft(RouteLateralX);

        public bool TutorialOffMainShaft => MovingInShaft && !OnMainShaft(RouteLateralX);
        public int TutorialShaftDirection => NearestShaftX(RouteLateralX) < RouteLateralX ? -1 : 1;
        public int TutorialRejoinVerticalDirection => railFloor >= MaxTravelFloor ? -1 : 1;
        public bool TutorialReadyToRejoin
            => OnFloorRail && Mathf.Approximately(RouteLateralX, NearestShaftX(RouteLateralX));

        public bool TryGetTutorialShaftScreenPosition(out Vector3 screen)
        {
            screen = default;
            Camera camera = ShaftCamera;
            if (camera == null || !camera.enabled || exteriorCar == null
                || exteriorCar.parent == null) return false;
            Vector3 local = CrazyTravelLocalPosition(NearestShaftX(RouteLateralX), travelFloor);
            screen = camera.WorldToScreenPoint(exteriorCar.parent.TransformPoint(local));
            return screen.z > 0f;
        }

        // A side stop on the floor the car is riding (the tutorial lights up the next one).
        public bool TryGetTutorialStopScreenPosition(int stop, out Vector3 screen)
        {
            screen = default;
            Camera camera = ShaftCamera;
            if (camera == null || !camera.enabled || exteriorCar == null
                || exteriorCar.parent == null) return false;
            Vector3 local = CrazyTravelLocalPosition(StopWorldX(stop), OnFloorRail ? railFloor : travelFloor);
            screen = camera.WorldToScreenPoint(exteriorCar.parent.TransformPoint(local));
            return screen.z > 0f;
        }

        // The two centre shafts plus the lane-change space between them.
        bool OnMainShaft(float x) => x >= LeftShaftX - ShaftAlignReach && x <= RightShaftX + ShaftAlignReach;

        Vector3 CrazyTravelLocalPosition(float baseX, float logicalFloor)
        {
            logicalFloor = Mathf.Clamp(logicalFloor, 0f, ElevatorRound.Floors - 1f);
            float y = logicalFloor * ShaftFloorHeight + 1.4f;
            return new Vector3(baseX, y, -.8f);
        }

        Quaternion CrazyTravelLocalRotation(float logicalFloor, float collisionKick)
        {
            return exteriorCarHomeRotation * Quaternion.Euler(
                0f, CarSpinDegrees, collisionKick * (Seat == 0 ? -4.5f : 4.5f));
        }

        void ResetRouteLateral()
        {
            routeLateralX = Match != null
                ? Match.LaneX(this)
                : ElevatorMatchType.ShaftCenterX + (Seat == 0 ? -SoloShaftOffset : SoloShaftOffset);
            routeLateralReady = true;
            railRiding = false;
            railVelocity = 0f;
            ClearRouteTurns();
            teleportCooldown = 0f;
            warpFxStarted = float.NegativeInfinity;
        }

        void ClearRouteTurns()
        {
            pendingRailDirection = pendingTrackDirection = 0;
            railCatchBlockFloor = -1;
            trackCatchBlockX = float.NaN;
        }

        // Vertical track under x at this floor: a centre shaft or a short side track.
        bool TryGetVerticalTrack(float x, float floor, out float trackX, out float bottom, out float top)
        {
            trackX = NearestShaftX(x);
            bottom = MinTravelFloor;
            top = MaxTravelFloor;
            if (OnMainShaft(x)) return true;
            int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
            for (int i = 0; i < SideTracks.Length; i++)
            {
                if (!SideTrackEnabledInRound(i, roundNumber)) continue;
                SideTrack track = SideTracks[i];
                float curvedX = SideTrackXAt(i, track, floor);
                if (Mathf.Abs(x - curvedX) > ShaftAlignReach) continue;
                if (floor < track.Bottom - .02f || floor > track.Top + .02f) continue;
                trackX = curvedX;
                bottom = Mathf.Max(track.Bottom, MinTravelFloor);
                top = Mathf.Min(track.Top, MaxTravelFloor);
                return bottom <= top && floor >= bottom - .02f && floor <= top + .02f;
            }
            return false;
        }

        static int AxisSign(float axis) => axis >= .5f ? 1 : axis <= -.5f ? -1 : 0;
        int ClampRailFloor(float floor) => Mathf.Clamp(Mathf.RoundToInt(floor), MinTravelFloor, MaxTravelFloor);
        int TowardCentre => routeLateralX < ElevatorMatchType.ShaftCenterX ? 1 : -1;
        float RouteSpeed => railRiding ? Mathf.Abs(railVelocity) : Mathf.Abs(travelVelocity);

        // The last key pressed decides where the car goes. Holding or tapping W/S on a
        // rail takes the next track; A/D on a track takes the next floor rail. With a
        // diagonal held, only the more recently pressed axis queues a turn, so holding
        // W then A rides left along the rail instead of climbing like stairs. Releasing
        // the newer key hands control back to the one still held. A tap stays queued
        // after release, and pressing the other axis cancels it.
        void ReadRouteInput(float horizontal, float vertical, bool boost)
        {
            if (strongCollisionRecoil && collisionRecoilTimer > 0f) return;
            routeSteer = horizontal;
            railBoost = boost;
            int h = AxisSign(horizontal), v = AxisSign(vertical);
            bool horizontalPressed = h != 0 && h != lastRouteHorizontal;
            bool verticalPressed = v != 0 && v != lastRouteVertical;
            lastRouteHorizontal = h;
            lastRouteVertical = v;
            if (horizontalPressed) routeHorizontalPrimary = true;
            else if (verticalPressed) routeHorizontalPrimary = false;
            // A fresh press is a deliberate turn: let it catch the rail/track just
            // left (the catch blocks only stop held diagonals from zig-zagging).
            if (horizontalPressed) railCatchBlockFloor = -1;
            if (verticalPressed) trackCatchBlockX = float.NaN;
            if (h == 0 && v != 0) routeHorizontalPrimary = false;
            else if (v == 0 && h != 0) routeHorizontalPrimary = true;
            bool wantsRail = h != 0 && routeHorizontalPrimary;
            bool wantsTrack = v != 0 && !routeHorizontalPrimary;
            if (h == 0) laneSwitchHeld = false;
            // Holding A/D between the centre shafts first changes lane; keep holding
            // and the car carries on onto the floor rail instead of stalling.
            else if (laneSwitchHeld && Match != null && !Match.LaneSwitching(this)) laneSwitchHeld = false;
            if (railRiding)
            {
                if (worldForcedRailTime > 0f) return;
                if (horizontalPressed && !verticalPressed) pendingTrackDirection = 0;
                if (wantsTrack) pendingTrackDirection = v;
                return;
            }
            if (verticalPressed && !horizontalPressed) pendingRailDirection = 0;
            if (!wantsRail) return;
            // The practice lesson demonstrates entering a floor rail; a lane
            // change on the first press would hide that action from the learner.
            bool sidewaysPractice = MenuManager.TutorialSidewaysPractice(this);
            if (horizontalPressed && !sidewaysPractice)
                laneSwitchHeld = TrySwitchDuelLane(h);
            if (h != 0 && (!laneSwitchHeld || sidewaysPractice)) pendingRailDirection = h;
        }

        // Where a queued sideways turn will happen: the next floor in the travel
        // direction, or the nearest floor when stopped. Drawn as a guide arrow.
        internal bool TryGetTurnPreview(out Vector3 world, out int direction)
        {
            world = default;
            direction = pendingRailDirection;
            if (IsNpc || direction == 0 || railRiding || phase != Phase.Moving || exteriorCar == null
                || exteriorCar.parent == null) return false;
            int floor = Mathf.Abs(travelVelocity) > .05f
                ? (travelVelocity > 0f ? Mathf.CeilToInt(travelFloor - .02f) : Mathf.FloorToInt(travelFloor + .02f))
                : Mathf.RoundToInt(travelFloor);
            floor = Mathf.Clamp(floor, MinTravelFloor, MaxTravelFloor);
            world = exteriorCar.parent.TransformPoint(new Vector3(RouteLateralX + direction * 4.5f,
                floor * ShaftFloorHeight + 1.2f, -2.4f));
            return true;
        }

        // In 1v1, A/D between the centre shafts still changes lane first.
        bool TrySwitchDuelLane(int direction)
        {
            if (Match == null || !OnMainShaft(RouteLateralX)) return false;
            int lane = Match.TrackNumber(this);
            Match.RequestTrack(this, direction);
            return Match.TrackNumber(this) != lane;
        }

        // Called once per frame around the travel steps.
        void BeginRouteFrame(float dt)
        {
            if (!routeLateralReady) ResetRouteLateral();
            teleportCooldown = Mathf.Max(0f, teleportCooldown - dt);
        }

        void EndRouteFrame(float dt)
        {
            if (!railRiding) FollowVerticalTrack(dt);
            routeSteer = 0f;
            railBoost = false;
        }

        // Momentum carries through the corner: the new axis starts at the old speed.
        void StartRailRide(int floor, int direction, float carriedSpeed)
        {
            worldForcedRailTime = 0f;
            railRiding = true;
            railFloor = floor;
            railDirection = direction >= 0 ? 1 : -1;
            railVelocity = railDirection * Mathf.Min(SpeedLimit, Mathf.Max(CruiseSpeed, carriedSpeed));
            travelVelocity = 0f;
            boostAxis = 0f;
            boostHeld = false;
            ClearRouteTurns();
            trackCatchBlockX = routeLateralX;
            PlayTrackTurn();
        }

        void LeaveRailOntoTrack()
        {
            int direction = pendingTrackDirection;
            float speed = Mathf.Min(SpeedLimit, Mathf.Max(CruiseSpeed, Mathf.Abs(railVelocity)));
            railRiding = false;
            travelFloor = railFloor;
            travelDirection = direction;
            travelVelocity = direction * speed;
            railVelocity = 0f;
            ClearRouteTurns();
            railCatchBlockFloor = railFloor;
            PlayTrackTurn();
        }

        // Floor rails use the same cruise, boost, and release-to-brake rules as vertical travel.
        void SteerRail(float dt)
        {
            if (worldForcedRailTime > 0f) return;
            if (strongCollisionRecoil && collisionRecoilTimer > 0f) return;
            railVelocity = Mathf.Clamp(railVelocity, -SpeedLimit, SpeedLimit);
            int steer = AxisSign(routeSteer);
            if (steer != 0 && steer != railDirection)
                railDirection = steer;
            if (railBoost && steer != 0)
                railVelocity = ApplyBoost(railVelocity, steer, dt);
            else if (steer != 0) railVelocity = EaseTowardCruise(railVelocity, steer, dt);
            else if (!IsNpc && pendingTrackDirection != 0 && TryGetGlideToTrack(out int glide))
            {
                // W/S held on a rail: glide on to the next track instead of braking short of it.
                railDirection = glide;
                railVelocity = EaseTowardCruise(railVelocity, glide, dt);
            }
            else railVelocity = EaseTowardStop(railVelocity, dt);
        }

        // Direction to the nearest track that continues the queued way from this rail.
        // Keeps the current direction while moving; picks the closer track from a stop.
        bool TryGetGlideToTrack(out int direction)
        {
            int found = 0;
            float best = float.PositiveInfinity;
            int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
            void Consider(float x, int bottom, int top)
            {
                bottom = Mathf.Max(bottom, MinTravelFloor);
                top = Mathf.Min(top, MaxTravelFloor);
                if (railFloor < bottom || railFloor > top) return;
                if (pendingTrackDirection > 0 ? railFloor >= top : railFloor <= bottom) return;
                if (Mathf.Abs(x - trackCatchBlockX) <= ShaftAlignReach) return;
                float offset = x - routeLateralX;
                int side = offset >= 0f ? 1 : -1;
                // While moving, only tracks ahead count, so the car never reverses on its own.
                if (Mathf.Abs(railVelocity) > .05f && side != (railVelocity > 0f ? 1 : -1)) return;
                if (Mathf.Abs(offset) >= best) return;
                best = Mathf.Abs(offset);
                found = side;
            }
            Consider(LeftShaftX, MinTravelFloor, MaxTravelFloor);
            Consider(RightShaftX, MinTravelFloor, MaxTravelFloor);
            for (int i = 0; i < SideTracks.Length; i++)
                if (SideTrackEnabledInRound(i, roundNumber))
                    Consider(SideTrackXAt(i, SideTracks[i], railFloor), SideTracks[i].Bottom, SideTracks[i].Top);
            direction = found;
            return found != 0;
        }

        // A Goblin aboard dashes along floor rails.
        const float GoblinRailDash = 1.8f;
        float RailDashMultiplier => round != null && round.HasOnboardFeature(PassengerFeature.ForestShortcut)
            ? GoblinRailDash : 1f;

        void AdvanceRailStep(float dt)
        {
            travelFloor = Mathf.MoveTowards(travelFloor, railFloor, RailSettleSpeed * dt);
            SteerRail(dt);
            float before = routeLateralX;
            // Vines hold the car briefly, then release it into the shove.
            float vineRelease = worldVineTime > 0f ? Mathf.SmoothStep(.18f, .75f, 1.5f - worldVineTime) : 1f;
            routeLateralX += railVelocity * ShaftFloorHeight * vineRelease * RailDashMultiplier * dt;
            bool tutorialReturn = MenuManager.TutorialHoldsAtShaft(this)
                || MenuManager.TryGetTutorialStopFloor(this, out _);
            if (tutorialReturn && HoldAtTutorialShaft(before)) return;
            if (routeLateralX < GroundLeftX || routeLateralX > GroundRightX)
            {
                routeLateralX = Mathf.Clamp(routeLateralX, GroundLeftX, GroundRightX);
                railVelocity = 0f;
                notice = "End of the rail. Steer back, or use " + GameplayVerticalKeys + " to take a track.";
            }
            bool warped = CheckTeleportGates(before, routeLateralX);
            if (!warped && !tutorialReturn && pendingTrackDirection != 0 && !(strongCollisionRecoil && collisionRecoilTimer > 0f))
                TryTurnOntoTrack(before, routeLateralX);
            Match?.SyncTrackFromLateral(this, routeLateralX);
        }

        bool HoldAtTutorialShaft(float before)
        {
            float shaft = NearestShaftX(before);
            if (!ReachedTutorialTarget(before, routeLateralX, shaft)) return false;
            routeLateralX = shaft;
            railVelocity = 0f;
            Match?.SyncTrackFromLateral(this, shaft);
            bool canTurn = pendingTrackDirection > 0 && railFloor < MaxTravelFloor
                || pendingTrackDirection < 0 && railFloor > MinTravelFloor;
            if (canTurn) LeaveRailOntoTrack();
            return true;
        }

        void TryTurnOntoTrack(float fromX, float toX)
        {
            if (Mathf.Abs(toX - trackCatchBlockX) > ShaftAlignReach) trackCatchBlockX = float.NaN;
            bool found = TrackCatches(fromX, toX, LeftShaftX, MinTravelFloor, MaxTravelFloor)
                || TrackCatches(fromX, toX, RightShaftX, MinTravelFloor, MaxTravelFloor);
            int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
            for (int i = 0; i < SideTracks.Length; i++)
            {
                if (!SideTrackEnabledInRound(i, roundNumber)) continue;
                SideTrack track = SideTracks[i];
                found = found || TrackCatches(fromX, toX, SideTrackXAt(i, track, railFloor), track.Bottom, track.Top);
            }
            if (found) LeaveRailOntoTrack();
        }

        // The car passed (or is right at) a track that continues the queued way.
        bool TrackCatches(float fromX, float toX, float trackX, int bottom, int top)
        {
            bottom = Mathf.Max(bottom, MinTravelFloor);
            top = Mathf.Min(top, MaxTravelFloor);
            if (Mathf.Abs(trackX - trackCatchBlockX) <= ShaftAlignReach) return false;
            if (railFloor < bottom || railFloor > top) return false;
            bool continues = pendingTrackDirection > 0
                ? railFloor < Mathf.Min(top, MaxTravelFloor)
                : railFloor > bottom;
            if (!continues) return false;
            bool crossed = (fromX - trackX) * (toX - trackX) <= 0f;
            return crossed || Mathf.Abs(toX - trackX) <= TrackCatchGrace;
        }

        bool TryTurnOntoRail(float floorPosition)
        {
            if (railCatchBlockFloor >= 0 && Mathf.Abs(floorPosition - railCatchBlockFloor) > RailCatchGrace)
                railCatchBlockFloor = -1;
            if (pendingRailDirection == 0) return false;
            int floor = Mathf.RoundToInt(floorPosition);
            if (floor < MinTravelFloor || floor > MaxTravelFloor || floor == railCatchBlockFloor
                || Mathf.Abs(floorPosition - floor) > RailCatchGrace)
                return false;
            StartRailRide(floor, pendingRailDirection, Mathf.Abs(travelVelocity));
            return true;
        }

        void FollowVerticalTrack(float dt)
        {
            float targetX = Match != null && OnMainShaft(routeLateralX) ? Match.LaneX(this)
                : TryGetVerticalTrack(routeLateralX, travelFloor, out float trackX, out _, out _) ? trackX
                : routeLateralX;
            routeLateralX = Mathf.MoveTowards(routeLateralX, targetX, TrackGlideSpeed * dt);
        }

        // Vertical travel stays on its track. A queued A/D turn takes the next floor
        // rail; the broken end of a side track rolls straight onto its floor rail.
        float ConstrainToRoute(float before, float candidate, ref float velocity)
        {
            if (!TryGetVerticalTrack(RouteLateralX, before, out _, out float bottom, out float top))
            {
                StartRailRide(ClampRailFloor(before), TowardCentre, Mathf.Abs(velocity));
                return before;
            }
            bottom = Mathf.Max(bottom, MinTravelFloor);
            top = Mathf.Min(top, MaxTravelFloor);
            float clamped = Mathf.Clamp(candidate, bottom, top);
            if (TryTurnOntoRail(clamped)) return railFloor;
            if (!Mathf.Approximately(clamped, candidate))
            {
                if (!OnMainShaft(RouteLateralX))
                    StartRailRide(ClampRailFloor(clamped), TowardCentre, Mathf.Abs(velocity));
                velocity = 0f;
            }
            return clamped;
        }

        // Departing a floor off the centre shafts starts on that floor's rail.
        void PrepareRouteDeparture()
        {
            railRiding = false;
            railVelocity = 0f;
            ClearRouteTurns();
            if (!TryGetVerticalTrack(RouteLateralX, travelFloor, out _, out _, out _))
                StartRailRide(ClampRailFloor(travelFloor), TowardCentre, 0f);
        }

        bool TeleportGateOpen(TeleportGate gate) =>
            !MenuManager.TutorialActive
            && TeleportersEnabledInRound(GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1)
            && gate.Floor >= MinTravelFloor && gate.Floor <= MaxTravelFloor
            && gate.Target >= MinTravelFloor && gate.Target <= MaxTravelFloor;

        bool CheckTeleportGates(float fromX, float toX)
        {
            if (teleportCooldown > 0f || Mathf.Approximately(fromX, toX)) return false;
            foreach (TeleportGate gate in TeleportGates)
            {
                if (gate.Floor != railFloor || !TeleportGateOpen(gate)) continue;
                if (gate.X < Mathf.Min(fromX, toX) || gate.X > Mathf.Max(fromX, toX)) continue;
                ApplyTeleportGate(gate);
                return true;
            }
            return false;
        }

        void ApplyTeleportGate(TeleportGate gate)
        {
            float speed = Mathf.Max(CruiseSpeed, Mathf.Abs(railVelocity));
            // Send the car back toward the playable rail on arrival. Its next
            // steering input can still reverse it or queue a vertical turn.
            railDirection = gate.X < ElevatorMatchType.ShaftCenterX ? 1 : -1;
            railVelocity = railDirection * speed;
            routeLateralX = gate.X;
            railFloor = gate.Target;
            travelFloor = gate.Target;
            trackCatchBlockX = float.NaN;
            teleportCooldown = TeleportCooldownSeconds;
            routeBoostPulse = 1f;
            if (exteriorCar != null)
            {
                Transform world = exteriorCar.parent;
                warpFxEntrance = world.TransformPoint(CrazyTravelLocalPosition(gate.X, gate.Floor));
                warpFxExit = world.TransformPoint(CrazyTravelLocalPosition(gate.X, gate.Target));
                warpFxStarted = Time.time;
            }
            ElevatorManager cameraOwner = Match != null && Match.SharedShaftView ? Match.player : this;
            cameraOwner.KickShaftCamera(Vector2.up * Mathf.Sign(gate.Target - gate.Floor));
            if (!IsNpc || Match != null && Match.SharedShaftView)
                SfxManager.Instance?.PlayWarp();
            notice = "Warped to floor " + ElevatorRound.FloorNumber(gate.Target) + ".";
        }

        void PlayTrackTurn()
        {
            if (!IsNpc && phase == Phase.Moving && worldForcedRailTime <= 0f)
                SfxManager.Instance?.PlayTrackTurn();
        }

        float NearestShaftX(float x)
        {
            return Mathf.Abs(x - LeftShaftX) <= Mathf.Abs(x - RightShaftX)
                ? LeftShaftX : RightShaftX;
        }

        internal Vector2 ShaftRoutePosition => new Vector2(RouteLateralX,
            CollisionFloor * ShaftFloorHeight + 1.4f);

        internal Vector2 ShaftRouteVelocity => !MovingInShaft ? Vector2.zero
            : (OnFloorRail ? Vector2.right * railVelocity : Vector2.up * travelVelocity) * ShaftFloorHeight;

        internal void KickShaftCamera(Vector2 direction)
        {
            cameraImpactDirection = direction.normalized;
            cameraImpactTime = .26f;
            PunchShaftZoom(1f);
        }

        void UpdateCrazyTravelCamera(Vector3 carLocal, float dt)
        {
            Transform world = exteriorCar.parent;
            if (UsesShaftOverview)
            {
                FrameWholeShaft(world, dt);
                routeBoostPulse = Mathf.MoveTowards(routeBoostPulse, 0f, dt * 1.55f);
                UpdateSpeedFx(dt);
                return;
            }
            // Follow the car across the building on rails and side tracks;
            // stay framed on the centre shafts otherwise.
            bool followCar = railRiding || !OnMainShaft(carLocal.x);
            cameraFollowBlend = Mathf.MoveTowards(cameraFollowBlend, followCar ? 1f : 0f, dt * 1.6f);
            float cameraX = Mathf.Lerp(ElevatorMatchType.ShaftCenterX, carLocal.x,
                Mathf.Lerp(.18f, 1f, Mathf.SmoothStep(0f, 1f, cameraFollowBlend)));
            // Ignore tiny vertical changes, then ease the camera through reversals and warps.
            Vector2 framing = new Vector2(cameraX, carLocal.y);
            if (cameraFramingFrame < 0)
            {
                cameraFraming = framing;
                cameraFramingVelocity = Vector2.zero;
                cameraLookAhead = cameraRivalOffset = Vector2.zero;
                cameraPullback = cameraImpactTime = 0f;
            }
            else
            {
                Vector2 followTarget = framing;
                if (Mathf.Abs(framing.y - cameraFraming.y) < CameraVerticalDeadZone)
                {
                    followTarget.y = cameraFraming.y;
                    cameraFramingVelocity.y = 0f;
                }
                float followTime = Mathf.Lerp(CameraFollowSmoothTime, .65f,
                    Mathf.Clamp01((framing - cameraFraming).magnitude / 80f));
                cameraFraming = Vector2.SmoothDamp(cameraFraming, followTarget,
                    ref cameraFramingVelocity, followTime, Mathf.Infinity, dt);
            }
            cameraFramingFrame = Time.frameCount;
            float stopViewBlend = phase == Phase.Docking
                ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(phaseTime / Mathf.Max(.01f, dockingSeconds)))
                : phase == Phase.Opening ? 1f : 0f;
            float cameraHeight = Mathf.Lerp(5.2f, StopCameraHeight, stopViewBlend);
            float cameraDepth = Mathf.Lerp(-34f, StopCameraDepth, stopViewBlend);
            Vector2 focus = FrameShaftAction(carLocal, dt);
            Vector3 cameraLocal = new Vector3(focus.x, focus.y + cameraHeight,
                cameraDepth - cameraPullback + Mathf.Max(0f, carLocal.z + .8f) * .18f);
            if (cameraImpactTime > 0f)
            {
                float impact = cameraImpactTime / .26f;
                Vector2 kick = cameraImpactDirection * (.68f * Mathf.Sin((1f - impact) * Mathf.PI) * impact);
                cameraLocal += (Vector3)kick;
                cameraImpactTime = Mathf.Max(0f, cameraImpactTime - dt);
            }

            routeBoostPulse = Mathf.MoveTowards(routeBoostPulse, 0f, dt * 1.55f);
            if (phase == Phase.Moving)
            {
                float clock = Time.unscaledTime;
                float strength = shaftTravelShake * travelShakeBlend;
                cameraLocal += new Vector3(Mathf.Sin(clock * 15f), Mathf.Sin(clock * 21f) * .65f, 0f)
                    * strength;
            }

            Vector3 targetLocal = new Vector3(focus.x, focus.y + .9f, carLocal.z);
            // Keep the camera and its focus within the full playable shaft envelope.
            // The floor-zero edge prevents the view from drifting beneath the level.
            Bounds cameraBounds = ShaftCameraBounds;
            cameraLocal = cameraBounds.ClosestPoint(cameraLocal);
            targetLocal = cameraBounds.ClosestPoint(targetLocal);
            exteriorCamera.transform.position = world.TransformPoint(cameraLocal);
            Vector3 targetWorld = world.TransformPoint(targetLocal);
            exteriorCamera.transform.rotation = Quaternion.LookRotation(
                targetWorld - exteriorCamera.transform.position, world.up);
            exteriorCamera.orthographic = false;
            UpdateSpeedFx(dt);
            // The view widens as the car speeds up, so going fast reads at a glance.
            float travelFieldOfView = Mathf.Lerp(61f + SpeedFovWiden * speedFx, 55f, routeBoostPulse);
            exteriorCamera.fieldOfView = Mathf.Lerp(travelFieldOfView, StopCameraFieldOfView, stopViewBlend);
        }

        void FrameWholeShaft(Transform world, float dt)
        {
            const float fov = 52f;
            const float pitch = 4f;
            const float fullHalfWidth = GroundTrackSpan + 3.5f;
            const float halfDepth = 2.5f;
            float bottom = MinTravelFloor * ShaftFloorHeight - .8f;
            float top = MaxTravelFloor * ShaftFloorHeight + 3.8f;
            float fullHalfHeight = (top - bottom) * .5f;
            float tanVertical = Mathf.Tan(fov * .5f * Mathf.Deg2Rad);
            float tanHorizontal = tanVertical * Mathf.Max(.1f, exteriorCamera.aspect);

            float viewHeight = Mathf.Max(1f, exteriorCamera.pixelHeight);
            float hudBottom = Match != null && Match.SharedShaftView
                ? Match.SharedShaftHudBottom : viewHeight * .12f;
            float safeTop = Mathf.Clamp(hudBottom / viewHeight + .022f, .115f, .28f);
            const float safeBottom = .041f;
            // Width-to-height ratio of the usable area under the HUD. The action
            // zoom frames the cars (see ElevatorManager.Juice.cs); between rounds
            // and when the cars are far apart it widens to the whole shaft.
            float usableAspect = .94f * tanHorizontal
                / Mathf.Max(.05f, (1f - safeTop - safeBottom) * tanVertical);
            UpdateShaftActionZoom(world, dt,
                new Vector2(ElevatorMatchType.ShaftCenterX, (top + bottom) * .5f),
                fullHalfHeight, fullHalfWidth, usableAspect,
                out Vector2 frameCentre, out float halfHeight);
            float halfWidth = halfHeight * usableAspect * .999f;
            float upperSlope = (1f - 2f * safeTop) * tanVertical;
            float lowerSlope = (2f * safeBottom - 1f) * tanVertical;
            Quaternion angle = Quaternion.Euler(pitch, 0f, 0f);
            Quaternion toCamera = Quaternion.Inverse(angle);
            float upper = float.NegativeInfinity, lower = float.PositiveInfinity;
            float nearest = float.PositiveInfinity;
            // Fit the projected corners to the usable viewport below the HUD.
            // Using each corner's own depth keeps the framing as tight as possible.
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 corner = toCamera * new Vector3(0f, halfHeight * y, halfDepth * z);
                    upper = Mathf.Max(upper, corner.y - corner.z * upperSlope);
                    lower = Mathf.Min(lower, corner.y - corner.z * lowerSlope);
                    nearest = Mathf.Min(nearest, corner.z);
                }
            float distance = Mathf.Max((upper - lower) / (upperSlope - lowerSlope),
                halfWidth / (.94f * tanHorizontal) - nearest);
            float rise = .5f * (upper + lower - (upperSlope + lowerSlope) * distance);
            Vector3 focus = new Vector3(frameCentre.x, frameCentre.y, 0f);
            Vector3 position = focus - angle * Vector3.forward * distance
                + angle * Vector3.up * rise;
            if (cameraImpactTime > 0f)
            {
                float remaining = cameraImpactTime / .26f;
                float kick = Mathf.Sin((1f - remaining) * Mathf.PI * 2f) * remaining;
                position += (Vector3)(cameraImpactDirection * (.7f * kick));
                cameraImpactTime = Mathf.Max(0f, cameraImpactTime - dt);
            }
            exteriorCamera.orthographic = false;
            exteriorCamera.fieldOfView = fov;
            exteriorCamera.farClipPlane = Mathf.Max(exteriorCamera.farClipPlane, distance + 80f);
            exteriorCamera.transform.SetPositionAndRotation(world.TransformPoint(position), world.rotation * angle);
            if (WorldOwner == this || WorldOwner.exteriorCamera == null || !WorldOwner.exteriorCamera.enabled)
                WorldOwner.FitAuthoredBackdrop(world, exteriorCamera);
        }

        Vector2 FrameShaftAction(Vector2 car, float dt)
        {
            // Follow momentum for less than half a second and keep the car in the foreground.
            bool liveTravel = ShowingLiveShaftAction;
            Vector2 ahead = liveTravel ? Vector2.ClampMagnitude(ShaftRouteVelocity * .32f, 5.5f) : Vector2.zero;
            float ease = 1f - Mathf.Exp(-5.5f * dt);
            cameraLookAhead = Vector2.Lerp(cameraLookAhead, ahead, ease);

            Vector2 offset = Vector2.zero;
            float pullback = 0f;
            if (liveTravel && Match != null && Match.TryFrameRival(this, out Vector2 rival, out float blend))
            {
                offset = Vector2.ClampMagnitude((car + rival) * .5f - cameraFraming, 11f) * blend;
                Vector2 centre = cameraFraming + offset;
                float halfWidth = Mathf.Max(Mathf.Abs(car.x - centre.x), Mathf.Abs(rival.x - centre.x)) + 4f;
                float halfHeight = Mathf.Max(Mathf.Abs(car.y - centre.y), Mathf.Abs(rival.y - centre.y)) + 4f;
                // Allow for two narrow split screen views and the temporary warp FOV.
                float halfView = Mathf.Max(halfHeight, halfWidth / exteriorCamera.aspect);
                float extraDistance = (halfView / Mathf.Tan(27.5f * Mathf.Deg2Rad)) - 33f;
                pullback = Mathf.Clamp(extraDistance, 4f, 15f) * blend;
            }
            cameraRivalOffset = Vector2.Lerp(cameraRivalOffset, offset, ease);
            cameraPullback = Mathf.Lerp(cameraPullback, pullback, ease);
            return cameraFraming + cameraRivalOffset + cameraLookAhead * (1f - .8f * cameraPullback / 15f);
        }

        bool ShowingLiveShaftAction => showingTravelView && !MenuManager.TutorialActive
            && (phase == Phase.Moving || phase == Phase.Docking);

        // ---------- Speed feedback ----------
        // 0 at cruising speed, 1 at the speed limit. Drives the FOV, speed lines and car trail.
        const float SpeedFovWiden = 10f;
        float speedFx;
        Renderer[] exteriorCarRenderers;

        void UpdateSpeedFx(float dt)
        {
            float target = phase == Phase.Moving && !paused
                ? Mathf.InverseLerp(CruiseSpeed * 1.08f, SpeedLimit, RouteSpeed) : 0f;
            speedFx = Mathf.MoveTowards(speedFx, target, dt * (target > speedFx ? 3f : 1.6f));
        }

        static float Hash01(int n) => Mathf.Repeat(Mathf.Sin(n * 12.9898f) * 43758.5453f, 1f);

        internal void DrawWarpFeedback(Camera camera, Rect view)
        {
            if (Event.current.type != EventType.Repaint || camera == null) return;
            float progress = (Time.time - warpFxStarted) / WarpFxSeconds;
            if (progress < 0f || progress >= 1f) return;
            float scale = MenuPresentation.GameplayHudScale(view.width, view.height);
            Color accent = TrackSecondaryColour(round.ActiveDimension);
            GUI.BeginGroup(view);
            DrawWarpBurst(camera, view, warpFxEntrance, accent, progress, scale);
            DrawWarpBurst(camera, view, warpFxExit, TrackPrimaryColour(round.ActiveDimension), progress, scale);
            GUI.EndGroup();
        }

        static void DrawWarpBurst(Camera camera, Rect view, Vector3 worldPoint, Color accent, float progress, float scale)
        {
            Vector3 projected = camera.WorldToScreenPoint(worldPoint);
            if (projected.z <= 0f) return;
            Vector2 centre = new Vector2(projected.x, Screen.height - projected.y) - view.position;
            float radius = Mathf.Lerp(14f, 52f, Mathf.Sqrt(progress)) * scale;
            Vector2 size = Vector2.one * (radius * 2f);
            accent.a = (1f - progress) * .9f;
            GUI.DrawTexture(new Rect(centre - size * .5f, size), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0f, MenuPresentation.DisplayColor(accent), 3f * scale, radius);
            for (int i = 0; i < 8; i++)
            {
                float angle = (i + progress * 1.2f) * Mathf.PI / 4f;
                Vector2 spark = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (radius * 1.2f);
                float diameter = (5f - 2f * progress) * scale;
                MenuPresentation.Paint(new Rect(spark - Vector2.one * diameter * .5f,
                    Vector2.one * diameter), accent);
            }
        }

        void DrawSpeedLines()
        {
            if (phase != Phase.Moving || speedFx <= .02f) return;
            Rect view = Match != null ? Match.ShaftViewRect(Seat) : new Rect(0f, 0f, Screen.width, Screen.height);
            float size = Mathf.Max(1f, view.height / 900f);
            bool sideways = railRiding;
            int direction = sideways ? (railVelocity >= 0f ? 1 : -1) : (travelVelocity >= 0f ? 1 : -1);
            if (Match == null || !Match.SharedShaftView)
            {
                DrawSpeedEdgeTint(view, sideways);
                DrawSpeedStreaks(view, size, sideways, direction);
            }
            DrawCarTrail(view, size, sideways, direction);
        }

        // The world's colour creeps in from the edges the car is racing along.
        void DrawSpeedEdgeTint(Rect view, bool sideways)
        {
            Color tint = WorldAccent(NearbyFloor);
            tint.a = .08f * speedFx;
            for (int band = 1; band <= 3; band++)
            {
                float depth = band * .045f;
                if (sideways)
                {
                    Panel(new Rect(view.x, view.y, view.width, view.height * depth), tint);
                    Panel(new Rect(view.x, view.yMax - view.height * depth, view.width, view.height * depth), tint);
                }
                else
                {
                    Panel(new Rect(view.x, view.y, view.width * depth, view.height), tint);
                    Panel(new Rect(view.xMax - view.width * depth, view.y, view.width * depth, view.height), tint);
                }
            }
        }

        // Wind streaks in the outer bands stream past opposite to the motion.
        void DrawSpeedStreaks(Rect view, float size, bool sideways, int direction)
        {
            int count = Mathf.RoundToInt(Mathf.Lerp(6f, 24f, speedFx));
            float clock = Time.unscaledTime * Mathf.Lerp(1.1f, 3.4f, speedFx);
            for (int i = 0; i < count; i++)
            {
                float lane = Hash01(i * 7 + 1);
                float band = lane < .5f ? lane * .56f : .72f + (lane - .5f) * .56f;
                float length = Mathf.Lerp(50f, 200f, speedFx) * Mathf.Lerp(.6f, 1.2f, Hash01(i * 3 + 2)) * size;
                float t = Mathf.Repeat(Hash01(i * 13 + 5) + clock * Mathf.Lerp(.8f, 1.3f, lane), 1f);
                Color streak = new Color(1f, 1f, 1f,
                    speedFx * Mathf.Lerp(.2f, .55f, Hash01(i * 11 + 4)) * Mathf.Sin(t * Mathf.PI));
                Rect line;
                if (sideways)
                {
                    float travel = view.width + length;
                    float x = direction > 0 ? view.xMax - t * travel : view.x - length + t * travel;
                    line = new Rect(x, view.y + band * view.height, length, 3f * size);
                }
                else
                {
                    float travel = view.height + length;
                    float y = direction > 0 ? view.y - length + t * travel : view.yMax - t * travel;
                    line = new Rect(view.x + band * view.width, y, 3f * size, length);
                }
                ClippedPanel(line, view, streak);
            }
        }

        // A few streaks trail off the back of the car itself.
        void DrawCarTrail(Rect view, float size, bool sideways, int direction)
        {
            if (!TryGetCarScreenRect(out Rect car)) return;
            bool shared = Match != null && Match.SharedShaftView;
            float length = Mathf.Lerp(24f, shared ? 77f : 150f, speedFx) * size;
            Color accent = shared ? (Seat == 0 ? MenuPresentation.Coral : MenuPresentation.Teal) : Gold;
            for (int i = 0; i < 4; i++)
            {
                float across = (i + .5f) / 4f;
                float flicker = Mathf.Lerp(.65f, 1f, Hash01(i * 5 + Mathf.FloorToInt(Time.unscaledTime * 18f)));
                float trail = length * flicker;
                Color streak = Color.Lerp(accent, MenuPresentation.Paper, across * .45f);
                streak.a = .65f * speedFx;
                Rect line = sideways
                    ? new Rect(direction > 0 ? car.x - trail : car.xMax, car.y + across * car.height, trail, 4f * size)
                    : new Rect(car.x + across * car.width, direction > 0 ? car.yMax : car.y - trail, 4f * size, trail);
                ClippedPanel(line, view, streak);
            }
        }

        bool TryGetCarScreenRect(out Rect rect)
        {
            rect = default;
            if (exteriorCar == null || exteriorCamera == null) return false;
            if (exteriorCarRenderers == null || exteriorCarRenderers.Length == 0)
                exteriorCarRenderers = exteriorCar.GetComponentsInChildren<Renderer>();
            bool any = false;
            Bounds bounds = default;
            foreach (Renderer part in exteriorCarRenderers)
            {
                if (part == null || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                if (!any) { bounds = part.bounds; any = true; }
                else bounds.Encapsulate(part.bounds);
            }
            if (!any) return false;
            Camera mapCamera = ShaftProjectionCamera;
            Vector3 low = mapCamera.WorldToScreenPoint(bounds.min);
            Vector3 high = mapCamera.WorldToScreenPoint(bounds.max);
            if (low.z <= 0f || high.z <= 0f) return false;
            rect = Rect.MinMaxRect(Mathf.Min(low.x, high.x), Screen.height - Mathf.Max(low.y, high.y),
                Mathf.Max(low.x, high.x), Screen.height - Mathf.Min(low.y, high.y));
            return true;
        }

        // Split-screen streaks must not spill into the other player's half.
        void ClippedPanel(Rect rect, Rect view, Color colour)
        {
            Rect clipped = Rect.MinMaxRect(Mathf.Max(rect.xMin, view.xMin), Mathf.Max(rect.yMin, view.yMin),
                Mathf.Min(rect.xMax, view.xMax), Mathf.Min(rect.yMax, view.yMax));
            if (clipped.width > 0f && clipped.height > 0f) Panel(clipped, colour);
        }

        void EnsureCrazyRouteMap()
        {
            if (WorldOwner != this || exteriorCar == null || exteriorCar.parent == null) return;
            Transform world = exteriorCar.parent;
            if (crazyRouteMap == null)
            {
                crazyRouteMap = world.Find(CrazyRouteMapName);
                if (crazyRouteMap == null)
                {
                    crazyRouteMap = new GameObject(CrazyRouteMapName).transform;
                    crazyRouteMap.SetParent(world, false);
                }
                routeLineMinFloor = routeLineMaxFloor = int.MinValue;
            }
            if (round != null && (routeLineMinFloor != round.MinFloor
                || routeLineMaxFloor != round.MaxFloor))
            {
                CreateCrazyRouteLines();
                routeLineMinFloor = round.MinFloor;
                routeLineMaxFloor = round.MaxFloor;
            }
            RefreshTeleportGateViews(world);
        }

        // Both ends of an active gate must stay within the current world.
        void RefreshTeleportGateViews(Transform world)
        {
            if (teleportGateViews == null)
            {
                Transform root = world.Find(TeleportGateRootName);
                if (root == null) return;
                teleportGateViews = new Transform[TeleportGates.Length];
                for (int i = 0; i < TeleportGates.Length; i++)
                {
                    Transform view = root.Find(TeleportGateName(i));
                    if (view == null) continue;
                    TeleportGate gate = TeleportGates[i];
                    teleportGateViews[i] = view;
                    view.localPosition = CrazyTravelLocalPosition(gate.X, gate.Floor);
                    TextMesh destination = view.Find("Destination")?.GetComponent<TextMesh>();
                    if (destination != null) destination.text = "F" + ElevatorRound.FloorNumber(gate.Target);
                    TextMesh label = view.Find("Label")?.GetComponent<TextMesh>();
                    if (label != null) label.text = "WARP";
                }
            }
            for (int i = 0; i < teleportGateViews.Length; i++)
            {
                Transform view = teleportGateViews[i];
                bool open = TeleportGateOpen(TeleportGates[i]);
                if (view != null && view.gameObject.activeSelf != open) view.gameObject.SetActive(open);
            }
        }

        public static string TeleportGateName(int index) => "Teleport gate " + index;

        // Floor rails, side tracks and gates are baked into ExteriorWorld (WorldBandShaftBuilder).
        void CreateCrazyRouteLines()
        {
            CreateRouteLine("Playable route left", LeftShaftX, round.MinFloor,
                round.MaxFloor, new Color32(200, 214, 229, 255));
            CreateRouteLine("Playable route right", RightShaftX, round.MinFloor,
                round.MaxFloor, new Color32(200, 214, 229, 255));
        }

        void CreateRouteLine(string name, float x, float startFloor, float endFloor, Color colour)
        {
            Transform route = crazyRouteMap.Find(name);
            if (route == null)
            {
                route = new GameObject(name).transform;
                route.SetParent(crazyRouteMap, false);
            }
            route.gameObject.layer = 28; // Elevator tracks: hidden by the cabin camera.
            var line = route.GetComponent<LineRenderer>();
            if (line == null) line = route.gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.startWidth = line.endWidth = .27f;
            line.numCornerVertices = 3;
            line.numCapVertices = 2;
            line.sharedMaterial = Mat(colour);
            line.SetPosition(0, new Vector3(x, startFloor * ShaftFloorHeight - .05f, -2.06f));
            line.SetPosition(1, new Vector3(x, endFloor * ShaftFloorHeight - .05f, -2.06f));
        }
    }
}
