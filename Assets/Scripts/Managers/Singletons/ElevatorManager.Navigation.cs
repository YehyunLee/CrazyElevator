using System.Collections.Generic;
using UnityEngine;
using CrazyElevator.Shared;
using ElevatorMatchType = CrazyElevator.Match.ElevatorMatch;

namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;

    // Every floor has five stops: far left, left, the centre shafts, right, far right.
    // Riders wait at one stop and want another, so the shaft map is what you navigate.
    public sealed partial class ElevatorManager
    {
        // Offsets from the shaft centre. Side stops sit on the side-track columns.
        public static readonly float[] StopOffsets = { -18f, -10f, 0f, 10f, 18f };
        const float StopReach = 1.5f;
        const int CenterStop = ElevatorRound.CenterStop;
        int dockingStop = CenterStop;
        float dockingStartX, dockingTargetX;
        static readonly Color MapSteel = new Color32(40, 47, 65, 255);
        static readonly Color[] MapSkyColours =
        {
            new Color32(65, 78, 101, 255),  // Office
            new Color32(77, 59, 105, 255),  // Candy
            new Color32(24, 68, 85, 255),   // Underwater
            new Color32(48, 59, 76, 255),   // Forest
            new Color32(40, 30, 69, 255)    // Space
        };

        static Color ShaftPalette(int dimension) => MapSkyColours[Mathf.Clamp(dimension, 0, MapSkyColours.Length - 1)];

        static Color TrackPrimaryColour(int dimension)
        {
            switch (dimension)
            {
                case 1: return new Color32(255, 119, 190, 255); // Candy pink
                case 2: return new Color32(83, 224, 232, 255);   // Water cyan
                case 3: return new Color32(139, 226, 164, 255);  // Forest leaf
                case 4: return new Color32(130, 169, 255, 255);  // Space blue
                default: return new Color32(128, 173, 224, 255); // Office steel
            }
        }

        static Color TrackSecondaryColour(int dimension)
        {
            switch (dimension)
            {
                case 1: return new Color32(115, 236, 199, 255); // Candy mint
                case 2: return new Color32(255, 167, 143, 255); // Water coral
                case 3: return new Color32(218, 151, 238, 255); // Forest bloom
                case 4: return new Color32(207, 151, 255, 255); // Space violet
                default: return new Color32(181, 204, 230, 255);
            }
        }

        // These are authored groups in Assets/Prefabs/Resources/ExteriorWorld.prefab.
        // Keep every band editable; a round only toggles its visible world art.
        void SyncRoundWorldVisibility()
        {
            if (WorldOwner != this || round == null || round.ActiveDimension < 0
                || exteriorCar == null || exteriorCar.parent == null) return;
            Transform world = exteriorCar.parent;
            Color sky = ShaftPalette(round.ActiveDimension);
            Color trackAccent = TrackPrimaryColour(round.ActiveDimension);
            // Every track in a world shares its accent: centre guide rails, floor
            // rails and side tracks (see also StyleThemedSideTrack).
            SyncShaftBounds(world, Color.Lerp(MapSteel, trackAccent, .8f));
            Transform bands = world.Find("Shaft World Bands");
            if (bands != null)
                foreach (Transform band in bands)
                {
                    int dimension = band.name.StartsWith("Office Band") ? 0
                        : band.name.StartsWith("Candy Band") ? 1
                        : band.name.StartsWith("Water Band") ? 2 : -1;
                    if (dimension >= 0)
                    {
                        if (dimension == round.ActiveDimension)
                        {
                            HideBandSpillover(world, band, round);
                            if (dimension == 0) HideOfficeOuterWalls(band);
                            else if (dimension == 1) HideCandyTopFloorSpillover(world, band, round);
                            GradeShaftScenery(band, sky, .08f);
                        }
                        band.gameObject.SetActive(dimension == round.ActiveDimension);
                    }
                }
            if (round.ActiveDimension == 0 && bands != null)
                SetOfficeTopArtBoundary(world, bands, round);

            Transform backdrops = world.Find("World Backdrops");
            if (backdrops != null)
                foreach (Transform backdrop in backdrops)
                {
                    if (backdrop.name == "Candy Backdrop")
                        backdrop.gameObject.SetActive(round.ActiveDimension == 1);
                    else if (backdrop.name == "Water Backdrop")
                        backdrop.gameObject.SetActive(round.ActiveDimension == 2);
                    else if (backdrop.name == "Forest Backdrop")
                        backdrop.gameObject.SetActive(false);
                    else if (backdrop.name == "Forest Illustration")
                        backdrop.gameObject.SetActive(round.ActiveDimension == 3);
                    else if (backdrop.name == "Space Backdrop")
                        backdrop.gameObject.SetActive(round.ActiveDimension == 4);
                    if (backdrop.gameObject.activeSelf) GradeShaftScenery(backdrop, sky, .10f);
                }

            Transform rails = world.Find("Floor Rails");
            if (rails != null)
                foreach (Transform rail in rails)
                    if (TryAuthoredFloorNumber(rail.name, "Floor rail ", out int floor))
                    {
                        rail.gameObject.SetActive(round.ContainsFloor(floor));
                        if (rail.gameObject.activeSelf) StyleFloorRail(rail, trackAccent);
                    }

            Transform sideTracks = world.Find("Side Tracks");
            if (sideTracks != null)
            {
                int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
                foreach (Transform trackView in sideTracks)
                {
                    if (!TryAuthoredFloorNumber(trackView.name, "Side track ", out int trackIndex)
                        || trackIndex < 0 || trackIndex >= SideTracks.Length) continue;
                    SideTrack track = SideTracks[trackIndex];
                    bool inWorld = track.Bottom < round.MaxFloor && track.Top > round.MinFloor;
                    if (inWorld) FitSideTrackToWorld(trackView, track, round.MinFloor, round.MaxFloor);
                    trackView.gameObject.SetActive(inWorld && SideTrackEnabledInRound(trackIndex, roundNumber));
                    if (trackView.gameObject.activeSelf)
                    {
                        StyleRailPart(trackView.Find("Spine"), Color.Lerp(MapSteel, trackAccent, .55f));
                        StyleRailPart(trackView.Find("Left post"), trackAccent);
                        StyleRailPart(trackView.Find("Right post"), trackAccent);
                        StyleRailPart(trackView.Find("Top bumper"), trackAccent);
                        StyleRailPart(trackView.Find("Bottom bumper"), trackAccent);
                        StyleThemedSideTrack(trackView, trackIndex, track,
                            round.ActiveDimension, round.MinFloor, round.MaxFloor);
                    }
                }
            }

            // Landings and floor signs are direct children of the world root.
            // Guide rails and side tracks have already been clipped to these floors.
            foreach (Transform part in world)
            {
                if (TryAuthoredFloorNumber(part.name, "Sign \u2022 ", out int signFloor))
                {
                    TextMesh sign = part.GetComponent<TextMesh>();
                    if (sign != null) sign.text = ElevatorRound.FloorNumber(signFloor).ToString();
                }
                if (TryAuthoredFloorNumber(part.name, "World landing ", out int floor)
                    || TryAuthoredFloorNumber(part.name, "Shaft landing ", out floor)
                    || TryAuthoredFloorNumber(part.name, "Sign \u2022 ", out floor))
                {
                    part.gameObject.SetActive(round.ContainsFloor(floor));
                    if (part.gameObject.activeSelf && part.name.Contains("landing"))
                        GradeShaftScenery(part, sky, .08f);
                }
            }
        }

        static void GradeShaftScenery(Transform root, Color sky, float strength)
        {
            var tint = new MaterialPropertyBlock();
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.GetComponent<TextMesh>() != null) continue;
                Material[] materials = renderer.sharedMaterials;
                if (materials.Length == 1 && materials[0] != null
                    && (materials[0].name == "Candy_Sky" || materials[0].name == "Candy_Hill"
                        || materials[0].name == "Water_Sky")) renderer.enabled = true;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material material = materials[i];
                    if (material == null) continue;
                    tint.Clear();
                    renderer.GetPropertyBlock(tint, i);
                    GradeSurfaceColour(material, tint, "_BaseColor", sky, strength);
                    GradeSurfaceColour(material, tint, "_Color", sky, strength);
                    GradeSurfaceColour(material, tint, "_StripeColor", sky, strength);
                    renderer.SetPropertyBlock(tint, i);
                }
            }
        }

        static void GradeSurfaceColour(Material material, MaterialPropertyBlock tint, string property,
            Color sky, float strength)
        {
            if (!material.HasProperty(property)) return;
            Color original = material.GetColor(property);
            Color graded = Color.Lerp(original, sky, strength);
            graded.a = original.a;
            tint.SetColor(property, graded);
        }

        // The artists' FBX is fitted to the whole camera, including the wide
        // shared view. Cache the authored transform so resizing never compounds.
        readonly Dictionary<Transform, (Vector3 position, Vector3 scale)> authoredBackdrops
            = new Dictionary<Transform, (Vector3, Vector3)>();
        readonly Dictionary<Transform, Vector3> authoredBackdropSkies = new Dictionary<Transform, Vector3>();

        void FitAuthoredBackdrop(Transform world, Camera camera)
        {
            Transform backdrops = world.Find("World Backdrops");
            if (backdrops == null || round.ActiveDimension == 0) return;
            if (round.ActiveDimension == 3)
            {
                FitForestIllustration(world, camera, backdrops.Find("Forest Illustration"));
                return;
            }
            string name = round.ActiveDimension == 1 ? "Candy Backdrop"
                : round.ActiveDimension == 2 ? "Water Backdrop"
                : "Space Backdrop";
            Transform backdrop = backdrops.Find(name);
            if (backdrop == null || !backdrop.gameObject.activeInHierarchy) return;
            Transform sky = backdrop.Find(round.ActiveDimension == 1 ? "BG" : "pPlane1");
            Renderer surface = sky != null ? sky.GetComponent<Renderer>() : null;
            if (surface == null) return;
            surface.enabled = true;
            if (!authoredBackdrops.TryGetValue(backdrop, out var authored))
            {
                authored = (backdrop.localPosition, backdrop.localScale);
                authoredBackdrops.Add(backdrop, authored);
            }
            backdrop.localPosition = authored.position;
            backdrop.localScale = authored.scale;
            if (!authoredBackdropSkies.TryGetValue(sky, out Vector3 skyScale))
            {
                skyScale = sky.localScale;
                authoredBackdropSkies.Add(sky, skyScale);
            }
            sky.localScale = skyScale;
            Bounds bounds = surface.bounds;
            Vector3 localCentre = world.InverseTransformPoint(bounds.center);
            Vector3 cameraPosition = world.InverseTransformPoint(camera.transform.position);
            Vector3 cameraForward = world.InverseTransformDirection(camera.transform.forward);
            if (Mathf.Abs(cameraForward.z) < .01f || bounds.size.x < .01f || bounds.size.y < .01f) return;
            float distance = (localCentre.z - cameraPosition.z) / cameraForward.z;
            if (distance <= 0f) return;
            Vector3 screenCentre = cameraPosition + cameraForward * distance;
            float height = 2f * distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) * 1.4f;
            float width = height * camera.aspect;
            Vector3 worldScale = world.lossyScale;
            float authoredHeight = bounds.size.y / Mathf.Max(.001f, Mathf.Abs(worldScale.y));
            backdrop.localScale = authored.scale * (height / authoredHeight);
            float skyWidth = surface.bounds.size.x / Mathf.Max(.001f, Mathf.Abs(worldScale.x));
            if (skyWidth > .01f && skyWidth < width)
                sky.localScale = Vector3.Scale(skyScale, new Vector3(width / skyWidth, 1f, 1f));
            // Tilted sky planes need extra coverage at the far edge of the view.
            sky.localScale *= 1.25f;
            Vector3 resizedCentre = world.InverseTransformPoint(surface.bounds.center);
            backdrop.localPosition += new Vector3(screenCentre.x - resizedCentre.x,
                screenCentre.y - resizedCentre.y, 0f);
        }

        static void FitForestIllustration(Transform world, Camera camera, Transform illustration)
        {
            if (illustration == null || !illustration.gameObject.activeInHierarchy) return;
            const float backdropDepth = 60f;
            const float safety = 1.16f;
            Vector3 cameraPosition = world.InverseTransformPoint(camera.transform.position);
            Vector3 cameraForward = world.InverseTransformDirection(camera.transform.forward);
            if (cameraForward.z <= .01f) return;
            float distance = (backdropDepth - cameraPosition.z) / cameraForward.z;
            if (distance <= 0f) return;

            Vector3 centre = cameraPosition + cameraForward * distance;
            float viewHeight = 2f * distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            float viewWidth = viewHeight * camera.aspect;
            Renderer renderer = illustration.GetComponent<Renderer>();
            Texture texture = renderer != null && renderer.sharedMaterial != null
                ? renderer.sharedMaterial.GetTexture("_BaseMap") : null;
            float imageAspect = texture != null && texture.height > 0
                ? texture.width / (float)texture.height : 1.43f;
            float height = Mathf.Max(viewHeight, viewWidth / imageAspect) * safety;
            illustration.localPosition = new Vector3(centre.x, centre.y, backdropDepth);
            illustration.localRotation = Quaternion.identity;
            illustration.localScale = new Vector3(height * imageAspect, height, 1f);
        }

        static void StyleFloorRail(Transform rail, Color accent)
        {
            StyleRailPart(rail.Find("Rail"), accent, .48f);
            StyleRailPart(rail.Find("Girder"), Color.Lerp(MapSteel, accent, .28f), .82f);
            StyleRailPart(rail.Find("Stop left"), accent);
            StyleRailPart(rail.Find("Stop right"), accent);
        }

        readonly Dictionary<Transform, (int dimension, int bottom, int top)> themedTrackStyleCache
            = new Dictionary<Transform, (int, int, int)>();

        void StyleThemedSideTrack(Transform view, int trackIndex, SideTrack track,
            int dimension, int minFloor, int maxFloor)
        {
            bool curved = dimension > 0;
            Transform themedRails = view.Find("Themed rails");
            if (themedRails == null) return;

            int bottom = Mathf.Max(track.Bottom, minFloor);
            int top = Mathf.Min(track.Top, maxFloor);
            if (themedTrackStyleCache.TryGetValue(view, out var cached)
                && cached.dimension == dimension && cached.bottom == bottom && cached.top == top)
                return;
            themedTrackStyleCache[view] = (dimension, bottom, top);

            themedRails.gameObject.SetActive(curved);
            foreach (string partName in new[] { "Spine", "Left post", "Right post" })
            {
                Transform part = view.Find(partName);
                Renderer mesh = part != null ? part.GetComponent<Renderer>() : null;
                if (mesh != null) mesh.enabled = !curved;
            }
            if (!curved || top <= bottom) return;

            int pointCount = Mathf.Max(9, Mathf.CeilToInt((top - bottom) * 8f) + 1);
            float centreFloor = (bottom + top) * .5f;
            Color main = TrackPrimaryColour(dimension);
            Color trim = TrackSecondaryColour(dimension);
            for (int railIndex = 0; railIndex < themedRails.childCount; railIndex++)
            {
                Transform railObject = themedRails.GetChild(railIndex);
                LineRenderer line = railObject.GetComponent<LineRenderer>();
                if (line == null) continue;
                line.enabled = true;
                line.useWorldSpace = false;
                line.positionCount = pointCount;
                line.startWidth = line.endWidth = railIndex == 1 ? .34f : .2f;
                Color lineColour = railIndex == 1 ? Color.Lerp(main, MapSteel, .25f) : main;
                line.startColor = line.endColor = lineColour;
                // The line material may ignore vertex colour; tint it directly too.
                var tint = new MaterialPropertyBlock();
                line.GetPropertyBlock(tint);
                tint.SetColor("_BaseColor", lineColour);
                tint.SetColor("_Color", lineColour);
                line.SetPropertyBlock(tint);

                float railOffset = railIndex == 0 ? -1.5f : railIndex == 2 ? 1.5f : 0f;
                float depth = railIndex == 1 ? .9f : 0f;
                var points = new Vector3[pointCount];
                for (int i = 0; i < pointCount; i++)
                {
                    float progress = i / (float)(pointCount - 1);
                    float floor = Mathf.Lerp(bottom, top, progress);
                    float bend = SideTrackCurveOffset(dimension, trackIndex, floor);
                    points[i] = new Vector3(railOffset + bend,
                        (floor - centreFloor) * ShaftFloorHeight, depth);
                }
                line.SetPositions(points);
            }
        }

        static void StyleRailPart(Transform part, Color colour, float height = 0f)
        {
            if (part == null) return;
            if (height > 0f)
            {
                Vector3 scale = part.localScale;
                scale.y = height;
                part.localScale = scale;
            }
            var renderer = part.GetComponent<Renderer>();
            if (renderer == null) return;
            var tint = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(tint);
            tint.SetColor("_BaseColor", colour);
            tint.SetColor("_Color", colour);
            tint.SetFloat("_StripeScale", 0f);
            renderer.SetPropertyBlock(tint);
        }

        void SyncShaftBounds(Transform world, Color guideRailColour)
        {
            // Trim the rails to the first and last playable landings.
            float bottom = round.MinFloor * ShaftFloorHeight;
            float top = round.MaxFloor * ShaftFloorHeight;
            float railHeight = top - bottom;
            float railCentre = (top + bottom) * .5f;

            foreach (string name in new[] { "Left guide rail", "Right guide rail" })
                FitGuideRail(world.Find(name), railHeight, railCentre, guideRailColour);

            Transform duelRails = world.Find("Duel guide rails");
            if (duelRails != null)
                foreach (Transform rail in duelRails)
                    FitGuideRail(rail, railHeight, railCentre, guideRailColour);

            Transform bottomCap = world.Find("Shaft bottom");
            if (bottomCap != null)
            {
                Vector3 position = bottomCap.localPosition;
                // Keep its lower face flush with the bottom floor.
                position.y = bottom + .2f;
                bottomCap.localPosition = position;
            }

            Transform topCap = world.Find("Shaft top");
            if (topCap != null)
                topCap.gameObject.SetActive(false);
        }

        static void FitGuideRail(Transform rail, float height, float centre, Color colour)
        {
            if (rail == null) return;
            StyleRailPart(rail, colour, height);
            Vector3 position = rail.localPosition;
            position.y = centre;
            rail.localPosition = position;
        }

        static void HideBandSpillover(Transform world, Transform band, ElevatorRound activeRound)
        {
            // The upper modules include loose walls and scenery as well as
            // floor roots, so identify spillover by world height.
            Transform[] parts = band.GetComponentsInChildren<Transform>(true);
            for (int i = 1; i < parts.Length; i++)
            {
                int floor = Mathf.RoundToInt(
                    world.InverseTransformPoint(parts[i].position).y / ShaftFloorHeight);
                if (!activeRound.ContainsFloor(floor))
                    parts[i].gameObject.SetActive(false);
            }
        }

        static void HideOfficeOuterWalls(Transform band)
        {
            // The authored edge panels span office floors 1 through 5 as single
            // meshes, so hide the two panels instead of trying to cut them per floor.
            foreach (Transform part in band.GetComponentsInChildren<Transform>(true))
                if (part.name == "Left Outer Wall" || part.name == "Right Outer Wall")
                    part.gameObject.SetActive(false);
        }

        static void SetOfficeTopArtBoundary(Transform world, Transform bands, ElevatorRound activeRound)
        {
            // Stretch the lowest office band to the visual cap. Keep the roof above
            // the last playable floor without adding another gameplay floor.
            float lowestBandY = float.MaxValue;
            foreach (Transform band in bands)
                if (band.name.StartsWith("Office Band"))
                    lowestBandY = Mathf.Min(lowestBandY,
                        world.InverseTransformPoint(band.position).y);
            if (lowestBandY == float.MaxValue) return;

            foreach (Transform band in bands)
            {
                if (!band.name.StartsWith("Office Band")) continue;
                Transform corridor = band.Find("Office Corridor");
                if (corridor == null) continue;

                bool isLowestBand = Mathf.Abs(
                    world.InverseTransformPoint(band.position).y - lowestBandY) < .01f;
                Transform backWall = corridor.Find("End Wall");
                Transform roof = corridor.Find("Ceiling");
                if (isLowestBand)
                {
                    float height = (activeRound.MaxFloor + 1) * ShaftFloorHeight - lowestBandY;
                    if (backWall != null)
                    {
                        Vector3 wallScale = backWall.localScale;
                        wallScale.y = height;
                        backWall.localScale = wallScale;
                        Vector3 wallPosition = backWall.localPosition;
                        wallPosition.y = height * .5f;
                        backWall.localPosition = wallPosition;
                        backWall.gameObject.SetActive(true);
                    }
                    if (roof != null)
                    {
                        Vector3 roofPosition = roof.localPosition;
                        roofPosition.y = height - .15f;
                        roof.localPosition = roofPosition;
                        roof.gameObject.SetActive(true);
                    }
                }
                else
                {
                    if (backWall != null) backWall.gameObject.SetActive(false);
                    if (roof != null) roof.gameObject.SetActive(false);
                }
            }
        }

        static void HideCandyTopFloorSpillover(Transform world, Transform band, ElevatorRound activeRound)
        {
            // Props on Candy's top floor extend past the final playable slab.
            Transform[] parts = band.GetComponentsInChildren<Transform>(true);
            Transform topFloor = null;
            foreach (Transform part in parts)
            {
                if (!part.name.StartsWith("Candy Floor ")) continue;
                int floor = Mathf.RoundToInt(
                    world.InverseTransformPoint(part.position).y / ShaftFloorHeight);
                if (floor == activeRound.MaxFloor)
                {
                    topFloor = part;
                    break;
                }
            }
            if (topFloor == null) return;

            foreach (Transform part in parts)
                if (part.name.StartsWith("Sky Puff")) part.gameObject.SetActive(false);
            foreach (Transform prop in topFloor)
                if (prop.name == "CottonCandyTree" || prop.name == "Petal"
                    || prop.localPosition.y > 7.5f)
                    prop.gameObject.SetActive(false);
        }

        static void FitSideTrackToWorld(Transform view, SideTrack track, int minFloor, int maxFloor)
        {
            int bottomFloor = Mathf.Max(track.Bottom, minFloor);
            int topFloor = Mathf.Min(track.Top, maxFloor);
            float bottom = bottomFloor * ShaftFloorHeight;
            float top = topFloor * ShaftFloorHeight;
            float height = top - bottom;
            Vector3 position = view.localPosition;
            position.y = (bottom + top) * .5f;
            view.localPosition = position;

            foreach (string name in new[] { "Left post", "Right post", "Spine" })
            {
                Transform post = view.Find(name);
                if (post == null) continue;
                Vector3 scale = post.localScale;
                scale.y = height;
                post.localScale = scale;
            }

            Transform topBumper = view.Find("Top bumper");
            if (topBumper != null)
            {
                // A clipped endpoint is the level boundary; don't leave a gray
                // bumper projecting above the top floor.
                topBumper.gameObject.SetActive(track.Top < maxFloor);
                if (topBumper.gameObject.activeSelf)
                {
                    Vector3 bumperPosition = topBumper.localPosition;
                    bumperPosition.y = height * .5f - .2f;
                    topBumper.localPosition = bumperPosition;
                }
            }
            Transform bottomBumper = view.Find("Bottom bumper");
            if (bottomBumper != null)
            {
                bottomBumper.gameObject.SetActive(track.Bottom > minFloor);
                if (bottomBumper.gameObject.activeSelf)
                {
                    Vector3 bumperPosition = bottomBumper.localPosition;
                    bumperPosition.y = -height * .5f + .2f;
                    bottomBumper.localPosition = bumperPosition;
                }
            }
        }

        static bool TryAuthoredFloorNumber(string name, string prefix, out int floor)
        {
            floor = -1;
            return name.StartsWith(prefix)
                && int.TryParse(name.Substring(prefix.Length).Split(' ')[0], out floor);
        }

        public static float StopWorldX(int stop) => ElevatorMatchType.ShaftCenterX + StopOffsets[stop];

        // The centre stop is whichever shaft (or duel lane) the car is on.
        float StopX(int stop) => stop != CenterStop ? StopWorldX(stop)
            : Match != null ? Match.LaneX(this) : NearestShaftX(RouteLateralX);

        int NearestStop(float x)
        {
            if (OnMainShaft(x)) return CenterStop;
            int best = CenterStop;
            for (int stop = 0; stop < ElevatorRound.Stops; stop++)
                if (Mathf.Abs(x - StopWorldX(stop)) < Mathf.Abs(x - StopWorldX(best))) best = stop;
            return best;
        }

        // The stop the car is passing right now, or -1 between stops.
        int StopOnTrack(float x)
        {
            if (OnMainShaft(x)) return CenterStop;
            for (int stop = 0; stop < ElevatorRound.Stops; stop++)
                if (Mathf.Abs(x - StopWorldX(stop)) <= StopReach) return stop;
            return -1;
        }

        public static string StopTag(int floor, int stop)
        {
            floor = ElevatorRound.FloorNumber(floor);
            switch (stop)
            {
                case 0: return "←←" + floor;
                case 1: return "←" + floor;
                case 3: return floor + "→";
                case 4: return floor + "→→";
                default: return floor.ToString();
            }
        }

        public static string DestinationTag(Rider rider) => StopTag(rider.Destination, rider.DestinationStop);
        static string PassengerFloorLabel(Rider rider)
            => (rider.DestinationStop == CenterStop ? "F" : "") + DestinationTag(rider);

        static string StopSide(int stop)
        {
            switch (stop)
            {
                case 0: return " FAR LEFT";
                case 1: return " LEFT";
                case 3: return " RIGHT";
                case 4: return " FAR RIGHT";
                default: return "";
            }
        }

        // Stopping also slides the car sideways onto the nearest stop ("lining up").
        void BeginStopLineUp(int stop)
        {
            dockingStop = stop;
            dockingStartX = RouteLateralX;
            dockingTargetX = StopX(dockingStop);
            dockingSeconds = Mathf.Clamp(Mathf.Max(dockingSeconds, Mathf.Abs(dockingTargetX - dockingStartX) / 18f), .22f, .6f);
            railRiding = false;
            railVelocity = 0f;
        }

        // Reaching an onboard rider's floor and stop docks there by itself; the doors then open as usual.
        [SerializeField, Tooltip("Dock automatically when a waiting passenger or onboard destination is reached.")]
        bool autoStopAtDestinations = true;

        bool AutoStopAtDestination()
        {
            if (!autoStopAtDestinations || phase != Phase.Moving || worldForcedRailTime > 0f) return false;
            int floor = NearbyFloor;
            if (Mathf.Abs(travelFloor - floor) > stopWindow) return false;
            int stop = StopOnTrack(RouteLateralX);
            if (stop < 0) return false;
            // The landing just left only re-docks for a pickup: a rider who appeared
            // there afterwards, or one reached by switching lanes. A short cooldown
            // stops a car that has just departed from docking straight back.
            bool sameDock = floor == round.Floor && stop == round.Stop;
            if (sameDock && Time.time - lastDepartureTime < .8f) return false;
            if (MenuManager.TutorialActive && !MenuManager.TutorialCanAutoStopAt(this, floor, stop))
                return false;
            foreach (Rider rider in round.Riders)
            {
                bool dropOff = round.Owns(rider) && !exiting.ContainsKey(rider)
                    && rider.Destination == floor && rider.DestinationStop == stop;
                // IsOffered also requires the elevator's current discrete floor,
                // so it is false while travelling toward this rider's landing.
                bool pickup = !rider.Boarded && round.IsQueuedAtStop(rider)
                    && rider.Origin == floor && rider.OriginStop == stop && HasBoardingSpace(rider)
                    && AtPickupLane(rider);
                if (sameDock && (!pickup || leftBehindRiders.Contains(rider))) continue;
                if (dropOff || pickup)
                {
                    RequestFloorStop();
                    return phase == Phase.Docking;
                }
            }
            return false;
        }

        void LineUpWithStop(float progress)
        {
            routeLateralX = Mathf.Lerp(dockingStartX, dockingTargetX, progress);
            if (progress >= 1f) Match?.SyncTrackFromLateral(this, routeLateralX);
        }

        // The tutorial keeps everyone at the shafts; afterwards riders spread out again.
        public void SetTutorialStops(bool centreOnly)
        {
            if (round == null) return;
            round.CenterStopsOnly = centreOnly;
            ElevatorManager other = Match == null ? null : Match.player == this ? Match.Rival : Match.player;
            if (other != null && other.round != null) other.round.CenterStopsOnly = centreOnly;
            round.AssignStops(centreOnly ? -1 : round.Floor);
        }

        // ---------- Destination beacons (shaft view) ----------
        // Where-to-go markers (drop-off and pickup tags, edge arrows) are drawn this much
        // larger than the rest of the HUD so they read from across the room on a big screen.
        internal const float NavigationScale = 1.8f;

        void DrawDestinationBeacons()
        {
            if (round == null || exteriorCamera == null || exteriorCar == null) return;
            Rider target = NearestDelivery();
            Rect view = Match != null ? Match.ViewRect(Seat) : new Rect(0f, 0f, Screen.width, Screen.height);
            float size = MenuPresentation.GameplayHudScale(view.width, view.height) * NavigationScale;
            if (target != null)
                DrawDestinationBeacon(view, size, target.Destination, target.DestinationStop, target.IsVip);
            else if (NearestDuelPickup() is Rider pickup)
                DrawDestinationBeacon(view, size, pickup.Origin, pickup.OriginStop, false, pickup: true,
                    x: PickupX(pickup));
        }

        internal Rider NearestDelivery()
        {
            if (round == null) return null;
            Rider target = null;
            float bestDistance = float.PositiveInfinity;
            foreach (Rider rider in round.Riders)
            {
                if (!round.Owns(rider) || exiting.ContainsKey(rider)) continue;
                if (target != null && target.IsVip && !rider.IsVip) continue;
                float distance = Mathf.Abs(rider.Destination - travelFloor) * ShaftFloorHeight
                    + Mathf.Abs(StopX(rider.DestinationStop) - RouteLateralX);
                if (target != null && target.IsVip == rider.IsVip && distance >= bestDistance) continue;
                target = rider;
                bestDistance = distance;
            }
            return target;
        }

        internal Vector3 MapPoint(float x, int floor)
            => exteriorCar.parent.TransformPoint(new Vector3(x, floor * ShaftFloorHeight, -2.15f));

        internal Vector3 MapLanding(Rider rider) => MapPoint(StopX(rider.DestinationStop), rider.Destination);

        // On screen the landing glows under a bouncing arrow. Off screen an arrow on the view edge points at it.
        void DrawDestinationBeacon(Rect view, float size, int floor, int stop, bool vip, bool pickup = false,
            float x = float.NaN)
        {
            if (float.IsNaN(x)) x = StopX(stop);
            float y = floor * ShaftFloorHeight;
            Vector2 spot = GuiPoint(new Vector3(x, y + 1.6f, BeaconDepth), out bool inFront);
            string label = (pickup ? "PICKUP " : "") + "F" + ElevatorRound.FloorNumber(floor) + StopSide(stop);
            if (inFront && Inset(view, 12f * size, 12f * size, 12f * size, 12f * size).Contains(spot))
                DrawLandingHighlight(view, size, x, y, stop == CenterStop ? 4.6f : 2.6f, label, vip);
            else
                DrawEdgePointer(view, size, spot, inFront, label, vip);
        }

        const float BeaconDepth = .7f;

        void DrawLandingHighlight(Rect view, float size, float x, float y, float halfWidth, string label, bool vip)
        {
            Vector2 left = GuiPoint(new Vector3(x - halfWidth, y + .1f, BeaconDepth), out _);
            Vector2 right = GuiPoint(new Vector3(x + halfWidth, y + .1f, BeaconDepth), out _);
            Vector2 top = GuiPoint(new Vector3(x, y + 4.2f, BeaconDepth), out _);
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 6f);
            Rect bar = Rect.MinMaxRect(Mathf.Min(left.x, right.x), left.y - 6f * size,
                Mathf.Max(left.x, right.x), left.y + 2f * size);
            ClippedPanel(Rect.MinMaxRect(bar.xMin, top.y, bar.xMax, bar.yMin), view,
                new Color(Gold.r, Gold.g, Gold.b, .1f + .1f * pulse));
            ClippedPanel(bar, view, new Color(Gold.r, Gold.g, Gold.b, .6f + .4f * pulse));

            float arrow = 34f * size;
            float bounce = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)) * 8f * size;
            Vector2 arrowCentre = new Vector2(top.x, top.y - arrow * .5f - bounce);
            DrawBeaconArrow(arrowCentre, 90f, arrow);
            Vector2 tagSize = BeaconTagSize(size, label);
            Rect tag = ClampInto(view, new Rect(top.x - tagSize.x * .5f,
                arrowCentre.y - arrow * .5f - 4f * size - tagSize.y, tagSize.x, tagSize.y));
            DrawBeaconTag(ClampInto(view, tag), size, label, vip);
        }

        void DrawEdgePointer(Rect view, float size, Vector2 target, bool inFront, string label, bool vip,
            Color? seatColour = null, int side = 0)
        {
            // Keep clear of the status HUD and route banner above and the controls below.
            Rect safe = Inset(view, 40f * size, view.height * .16f, 40f * size, view.height * .13f);
            Vector2 outward = inFront ? target - safe.center : safe.center - target;
            if (outward.sqrMagnitude < 1f) outward = Vector2.down;
            float reachX = Mathf.Abs(outward.x) > .01f ? safe.width * .5f / Mathf.Abs(outward.x) : float.MaxValue;
            float reachY = Mathf.Abs(outward.y) > .01f ? safe.height * .5f / Mathf.Abs(outward.y) : float.MaxValue;
            Vector2 pointing = outward.normalized;
            Vector2 tip = safe.center + outward * Mathf.Min(1f, Mathf.Min(reachX, reachY));

            float arrow = 52f * size;
            Vector2 tagSize = BeaconTagSize(size, label);
            float tagReach = Mathf.Abs(pointing.x) * tagSize.x * .5f + Mathf.Abs(pointing.y) * tagSize.y * .5f;
            Vector2 tagCentre = tip - pointing * (arrow + tagReach + 4f * size);
            Rect tag = new Rect(tagCentre - tagSize * .5f, tagSize);
            Rect arrowBox = new Rect(tip - pointing * arrow * .5f - Vector2.one * arrow * .5f, Vector2.one * arrow);

            // Move the arrow and tag together when the manifest is in the way.
            Vector2 shift = PassengerListClearance(Union(tag, arrowBox), 12f * size);
            // Pointers can all aim the same way: the pickup's stays centred, P1's leans left and
            // P2's right, far enough that none of them stack.
            shift.x += side * (tagSize.x * .5f + 75f * size);
            tag.position += shift;
            Vector2 arrowCentre = arrowBox.center + shift;
            if (inFront && (target - arrowCentre).sqrMagnitude > 1f) pointing = (target - arrowCentre).normalized;
            float nudge = (.5f + .5f * Mathf.Sin(Time.unscaledTime * 7f)) * 6f * size;
            DrawBeaconArrow(arrowCentre + pointing * nudge, Mathf.Atan2(pointing.y, pointing.x) * Mathf.Rad2Deg, arrow,
                seatColour);
            DrawBeaconTag(ClampInto(view, tag), size, label, vip, seatColour);
        }

        Vector2 BeaconTagSize(float size, string text)
        {
            int previousSize = calloutNumber.fontSize;
            calloutNumber.fontSize = Mathf.RoundToInt(20f * size);
            float width = calloutNumber.CalcSize(new GUIContent(text)).x + 20f * size;
            calloutNumber.fontSize = previousSize;
            return new Vector2(width, 34f * size);
        }

        void DrawBeaconTag(Rect tag, float size, string text, bool vip, Color? seatColour = null)
        {
            // A player's own drop-off wears that player's colour, so it reads without the words.
            if (seatColour is Color colour)
                MenuPresentation.Plaque(tag, colour, MenuPresentation.Ink, 2f);
            else
                DrawDestinationPlate(tag, vip ? MenuPresentation.Paper : MenuPresentation.Teal, vip);
            int previousSize = calloutNumber.fontSize;
            calloutNumber.fontSize = Mathf.RoundToInt(20f * size);
            MenuPresentation.Label(tag, new GUIContent(text), calloutNumber,
                vip && seatColour == null ? MenuPresentation.Ink : MenuPresentation.Paper);
            calloutNumber.fontSize = previousSize;
        }

        // Keep destination cues clear of the passenger list.
        Vector2 PassengerListClearance(Rect area, float pad)
        {
            if (!showPassengerList) return Vector2.zero;
            Rect cabin = PassengerListRect();
            if (cabin.width <= 0f) return Vector2.zero;
            cabin = new Rect(cabin.x - pad, cabin.y - pad, cabin.width + pad * 2, cabin.height + pad * 2);
            if (!cabin.Overlaps(area)) return Vector2.zero;
            float left = area.xMax - cabin.xMin, up = area.yMax - cabin.yMin;
            return left < up ? new Vector2(-left, 0f) : new Vector2(0f, -up);
        }

        internal void DrawBeaconArrow(Vector2 centre, float degrees, float length, Color? colour = null)
        {
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColour = GUI.color;
            GUIUtility.RotateAroundPivot(degrees, centre);
            GUI.color = colour ?? Gold;
            GUI.DrawTexture(new Rect(centre.x - length * .5f, centre.y - length * .5f, length, length), BeaconArrowTexture());
            GUI.color = previousColour;
            GUI.matrix = previousMatrix;
        }

        // A flat right-pointing HUD triangle with a dark rim; tinted gold when drawn.
        static Texture2D beaconArrowTexture;
        static Texture2D BeaconArrowTexture()
        {
            if (beaconArrowTexture != null) return beaconArrowTexture;
            const int size = 64;
            const float baseU = .1f, tipU = .95f, halfBase = .42f, rim = .08f;
            float slant = (tipU - baseU) / Mathf.Sqrt((tipU - baseU) * (tipU - baseU) + halfBase * halfBase);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size, v = Mathf.Abs((y + .5f) / size - .5f);
                    float halfHeight = halfBase * (tipU - u) / (tipU - baseU);
                    float inside = Mathf.Min(u - baseU, (halfHeight - v) * slant);
                    byte alpha = (byte)(Mathf.Clamp01(inside * size + .5f) * 255f);
                    pixels[y * size + x] = inside > rim
                        ? new Color32(255, 255, 255, alpha)
                        : new Color32(20, 18, 28, alpha);
                }
            beaconArrowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            beaconArrowTexture.SetPixels32(pixels);
            beaconArrowTexture.Apply(false, true);
            return beaconArrowTexture;
        }

        static Rect Inset(Rect r, float left, float top, float right, float bottom)
            => Rect.MinMaxRect(r.xMin + left, r.yMin + top, r.xMax - right, r.yMax - bottom);

        static Rect Union(Rect a, Rect b)
            => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        static Rect ClampInto(Rect view, Rect r)
        {
            r.x = Mathf.Clamp(r.x, view.x + 6f, view.xMax - r.width - 6f);
            r.y = Mathf.Clamp(r.y, view.y + 6f, view.yMax - r.height - 6f);
            return r;
        }

        Vector2 GuiPoint(Vector3 local, out bool inFront)
        {
            Vector3 screen = exteriorCamera.WorldToScreenPoint(exteriorCar.parent.TransformPoint(local));
            inFront = screen.z > 0f;
            return new Vector2(screen.x, Screen.height - screen.y);
        }

        // ---------- Waiting crowd (shaft view) ----------
        // The shared exterior world belongs to seat 0, so the crowd and hazards are spawned once.
        ElevatorManager WorldOwner => Match != null && Match.player != null ? Match.player : this;

        sealed class CrowdFigure
        {
            public Transform Root;
            public float Clock;
        }

        const float CrowdFloorRange = 3f;
        readonly Dictionary<Rider, CrowdFigure> crowd = new Dictionary<Rider, CrowdFigure>();
        Transform crowdRoot;

        PassengerView WaitingPassengerView(Rider rider)
        {
            ElevatorManager owner = WorldOwner;
            if (owner != this) return owner.WaitingPassengerView(rider);
            // The first visible model fixes this landing's finite passenger group.
            round.RevealQueue(rider.Origin, rider.OriginStop);
            if (crowdRoot == null)
            {
                crowdRoot = new GameObject("Shared floor passengers").transform;
                crowdRoot.SetParent(exteriorCar.parent, false);
            }
            if (!crowd.TryGetValue(rider, out CrowdFigure figure) || figure.Root == null)
            {
                PassengerView view = SpawnPassengerArt(rider, crowdRoot);
                view.name = rider.Name + " / floor queue";
                if (view.speech != null) view.speech.gameObject.SetActive(false);
                StyleDestinationTag(view.destination);
                figure = new CrowdFigure { Root = view.transform, Clock = Random.value * 10f };
                crowd[rider] = figure;
                PlaceWaitingPassenger(rider, figure);
            }
            return figure.Root.GetComponent<PassengerView>();
        }

        // A floor queue belongs to its landing, never to whichever car is
        // currently parked there. A second car cannot drag it to another lane.
        Vector3 WaitingCabinOrigin(Rider rider) => PhysicalCabinOrigin(PickupX(rider), rider.Origin);

        // The space between shafts is not a doorway. Centre riders wait in front
        // of one actual shaft, with a fixed lane for each captured queue slot.
        float CentreQueueLaneX(Rider rider)
        {
            int frontSlot = Mathf.Max(0, rider.PickupQueueSlot) / 3;
            bool right = (frontSlot + (Match != null ? rider.Origin : 0)) % 2 != 0;
            return right ? RightShaftX : LeftShaftX;
        }

        // Where a waiting rider can be picked up: exactly in front of their queue.
        internal float PickupX(Rider rider)
            => rider.OriginStop == CenterStop ? CentreQueueLaneX(rider) : StopWorldX(rider.OriginStop);

        // With only the front door, the car must be in the rider's own lane: a car
        // on the neighbouring centre shaft cannot board them. Drop-offs work from
        // either centre lane. The tutorial keeps its single-lane practice.
        const float PickupLaneReach = 1.2f;

        // Docked at the centre stop beside riders queued in the other lane.
        void WarnWrongPickupLane()
        {
            if (IsNpc || round == null || round.Stop != CenterStop || MenuManager.TutorialActive) return;
            foreach (Rider rider in round.Riders)
            {
                if (!round.IsOffered(rider) || AtPickupLane(rider)) continue;
                ShowActionFeedback("WRONG LANE! PULL UP IN FRONT OF THEM", false, true);
                notice = "Passengers only board through the front door. Switch lanes with "
                    + GameplayHorizontalKeys + " and stop in front of the queue.";
                return;
            }
        }
        // An Alien aboard beams riders in from either centre lane.
        internal bool AtPickupLane(Rider rider)
            => rider == null || MenuManager.TutorialActive || rider.OriginStop != CenterStop
                || Mathf.Abs(RouteLateralX - CentreQueueLaneX(rider)) <= PickupLaneReach
                || round != null && round.HasOnboardFeature(PassengerFeature.UfoLink) && OnMainShaft(RouteLateralX);

        Vector3 WaitingWorldPosition(Rider rider)
            => WaitingCabinOrigin(rider) + PhysicalCabinRotation * (WaitingQueuePosition(rider) * PhysicalCabinScale);

        void PlaceWaitingPassenger(Rider rider, CrowdFigure figure)
        {
            float wave = Mathf.Sin(figure.Clock * IdleBobSpeed + IdleBobPhase(rider));
            figure.Root.localPosition = WaitingWorldPosition(rider)
                + Vector3.up * (IdleBobHeight * wave * wave * PhysicalCabinScale);
            figure.Root.localRotation = PhysicalCabinRotation * Quaternion.Euler(0f, 180f, wave * IdleWaddleDegrees);
            float passengerScale = PassengerVisualScale;
            if (DisplayBuildingView)
                passengerScale = UsesShaftOverview ? OverviewPassengerVisualScale : ShaftPassengerVisualScale;
            figure.Root.localScale = Vector3.one * (PhysicalCabinScale * passengerScale);
            PassengerView view = figure.Root.GetComponent<PassengerView>();
            if (view.destination != null)
            {
                ElevatorManager rival = Match != null ? Match.Rival : null;
                bool cabinBadge = ShowsWaitingCabinBadge(rider)
                    || (rival != null && rival.ShowsWaitingCabinBadge(rider));
                view.destination.gameObject.SetActive(!cabinBadge);
                if (cabinBadge) return;
                string destination = PassengerFloorLabel(rider);
                view.destination.text = destination;
                view.destination.transform.position = figure.Root.TransformPoint(new Vector3(0f, 2.65f, 0f));
                Camera camera = exteriorCamera;
                if (InPassengerStop && round.IsOffered(rider)) camera = eye;
                else if (Match != null && Match.Rival != null && Match.Rival.InPassengerStop
                    && Match.Rival.round.IsOffered(rider)) camera = Match.Rival.eye;
                if (camera != null)
                    view.destination.transform.rotation = Quaternion.LookRotation(
                        view.destination.transform.position - camera.transform.position);
            }
        }

        bool ShowsWaitingCabinBadge(Rider rider)
            => extendedInterior && InPassengerStop && !BuildingView && round != null && round.IsOffered(rider);

        void UpdateShaftCrowd(float dt)
        {
            if (WorldOwner != this || round == null || exteriorCar == null || sceneView.passengers == null) return;
            float low = CurrentFloor, high = CurrentFloor;
            ElevatorManager rival = Match != null ? Match.Rival : null;
            if (rival != null)
            {
                low = Mathf.Min(low, rival.CurrentFloor);
                high = Mathf.Max(high, rival.CurrentFloor);
            }
            foreach (Rider rider in round.Riders)
            {
                crowd.TryGetValue(rider, out CrowdFigure figure);
                bool featuredVip = abilityIntroKind == "VIP" && abilityIntroVip == rider;
                bool movingWithUfo = !rider.Boarded && !rider.Resolved
                    && WorldOwner.worldEventPassengerMoved && WorldOwner.worldEventPassenger == rider
                    && round.Elapsed - WorldOwner.worldEventPassengerMoveStart < 1.15f;
                bool waiting = featuredVip || rider.Origin >= MinTravelFloor && rider.Origin <= MaxTravelFloor
                    && rider.Origin >= low - CrowdFloorRange
                    && rider.Origin <= high + CrowdFloorRange && round.IsQueuedAtStop(rider);
                // The tutorial only needs the riders a docked car is boarding;
                // the rest of the queue would pile up in front of the shafts.
                if (waiting && !featuredVip && MenuManager.TutorialActive)
                    waiting = TutorialBoardsFrom(this, rider) || TutorialBoardsFrom(rival, rider);
                if (waiting || movingWithUfo)
                {
                    if (figure == null || figure.Root == null)
                    {
                        WaitingPassengerView(rider);
                        figure = crowd[rider];
                    }
                    figure.Root.gameObject.SetActive(true);
                    figure.Clock += Mathf.Max(0f, dt);
                    PlaceWaitingPassenger(rider, figure);
                    if (movingWithUfo) AnimateSpacePassengerTransfer(WorldOwner, figure);
                    continue;
                }
                if (figure == null) continue;
                // Boarding reparents this exact figure; no second silhouette
                // remains walking/shrinking on the landing.
                if (rider.Boarded)
                {
                    ElevatorManager boardingCar = rival != null && rider.BoardedBySeat == rival.Seat ? rival : this;
                    boardingCar.AdoptWaitingFigure(rider);
                    continue;
                }
                if (rider.Resolved)
                {
                    ForgetWaitingFigure(rider);
                    if (rival != null) rival.ForgetWaitingFigure(rider);
                    if (figure.Root != null) Destroy(figure.Root.gameObject);
                    crowd.Remove(rider);
                }
                else if (figure.Root != null) figure.Root.gameObject.SetActive(false);
            }
        }

        static bool TutorialBoardsFrom(ElevatorManager car, Rider rider)
            => car != null && car.round != null && car.round.Floor == rider.Origin
                && car.CurrentPassengers.Count < ElevatorRound.PracticePassengersPerSeat
                && MenuManager.TutorialAllowsAutoBoarding(car);

        void ClearShaftCrowd()
        {
            foreach (CrowdFigure figure in crowd.Values)
                if (figure.Root != null) Destroy(figure.Root.gameObject);
            crowd.Clear();
        }

        void AnimateSpacePassengerTransfer(ElevatorManager owner, CrowdFigure figure)
        {
            if (owner == null || figure.Root == null) return;
            float progress = Mathf.Clamp01((round.Elapsed - owner.worldEventPassengerMoveStart) / 1.15f);
            float arc = Mathf.Sin(progress * Mathf.PI) * 1.7f;
            figure.Root.localPosition = Vector3.Lerp(owner.worldEventPassengerFrom,
                owner.worldEventPassengerTo, Mathf.SmoothStep(0f, 1f, progress)) + Vector3.up * arc;
            figure.Root.localRotation = Quaternion.Euler(0f, progress * 900f, 0f);
            float scale = PhysicalCabinScale * (1f + .15f * Mathf.Sin(progress * Mathf.PI));
            figure.Root.localScale = Vector3.one * scale;
        }
        // ---------- CPU navigation ----------
        int npcTargetStop = CenterStop;
        // The exact lane of a centre-stop pickup, or NaN when any centre lane will do.
        float npcTargetLaneX = float.NaN;

        // Pick the nearest useful stop: an onboard rider's destination or a waiting queue.
        public void NpcChooseFloor()
        {
            if (!IsBoarding || round == null) return;
            if (!FindNpcTarget(round.Floor, StopX(round.Stop), false, out int target, out int stop, out float laneX))
            {
                target = round.Floor < MaxTravelFloor ? round.Floor + 1 : Mathf.Max(MinTravelFloor, round.Floor - 1);
                stop = CenterStop;
                laneX = float.NaN;
            }
            npcTargetFloor = Mathf.Clamp(target, MinTravelFloor, MaxTravelFloor);
            npcTargetStop = stop;
            npcTargetLaneX = laneX;
            if (npcTargetFloor != round.Floor) travelDirection = npcTargetFloor > round.Floor ? 1 : -1;
            CloseAndTravel();
        }

        public void NpcDriveToStop()
        {
            if (strongCollisionRecoil && collisionRecoilTimer > 0f) return;
            if (phase != Phase.Moving || round == null || npcTargetFloor < 0) return;
            TickNpcBrain();
            float targetX = float.IsNaN(npcTargetLaneX) ? StopX(npcTargetStop) : npcTargetLaneX;
            if (railRiding)
            {
                NpcDriveRail(targetX);
                return;
            }
            if (npcTargetFloor == round.Floor && npcTargetStop == round.Stop
                && Mathf.Abs(travelFloor - round.Floor) > 1f)
                RetargetNpcAfterCollision();
            if (Mathf.Abs(npcTargetFloor - travelFloor) > .05f)
            {
                int targetDirection = npcTargetFloor > travelFloor ? 1 : -1;
                if (targetDirection != travelDirection)
                    travelDirection = targetDirection;
            }
            // Match the player's normal cruise by default. The CPU only boosts
            // on longer vertical runs, instead of accelerating continuously.
            boostAxis = travelDirection;
            boostHeld = Mathf.Abs(npcTargetFloor - travelFloor) > 1.5f;
            bool onTargetTrack = npcTargetStop == CenterStop
                ? OnMainShaft(RouteLateralX) && (float.IsNaN(npcTargetLaneX)
                    || Mathf.Abs(RouteLateralX - npcTargetLaneX) <= PickupLaneReach)
                : Mathf.Abs(RouteLateralX - targetX) <= StopReach;
            // On the wrong centre lane for a pickup: change lanes while climbing.
            if (!onTargetTrack && Match != null && npcTargetStop == CenterStop && OnMainShaft(RouteLateralX))
                Match.RequestTrack(this, npcTargetLaneX > RouteLateralX ? 1 : -1);
            if (onTargetTrack)
            {
                if (!CanStopAtFloor || NearbyFloor != npcTargetFloor) return;
                boostAxis = 0;
                boostHeld = false;
                RequestFloorStop();
            }
            else if (Mathf.Abs(npcTargetFloor - travelFloor) < 1f)
                pendingRailDirection = targetX > RouteLateralX ? 1 : -1;
        }

        // On the target floor's rail: ride to the stop. Otherwise head for the shafts and climb.
        void NpcDriveRail(float targetX)
        {
            boostAxis = 0f;
            boostHeld = false;
            if (railFloor == npcTargetFloor)
            {
                float distance = targetX - routeLateralX;
                routeSteer = Mathf.Sign(distance);
                railBoost = Mathf.Abs(distance) > 6f;
                if (Mathf.Abs(distance) <= 2.5f) RequestFloorStop();
                return;
            }
            // Ride to the nearest real track that leaves toward the target floor.
            // (Steering to the gap between the centre lanes parked the CPU on the
            // rail with no track to catch.)
            pendingTrackDirection = npcTargetFloor > railFloor ? 1 : -1;
            if (railFloor >= MaxTravelFloor) pendingTrackDirection = -1;
            else if (railFloor <= MinTravelFloor) pendingTrackDirection = 1;
            if (TryGetGlideToTrack(out int glide)) routeSteer = glide;
            else
            {
                float toLane = NearestShaftX(routeLateralX) - routeLateralX;
                routeSteer = Mathf.Abs(toLane) > .3f ? Mathf.Sign(toLane) : 0f;
            }
        }

        // ---------- CPU brain: re-plan while driving and never stay stuck ----------
        float npcReplanClock, npcStallClock;
        Vector2 npcStallAnchor;

        void TickNpcBrain()
        {
            float dt = Time.deltaTime;
            npcReplanClock -= dt;
            if (npcReplanClock <= 0f)
            {
                // Pickups get claimed and new ones appear: keep choosing the best
                // target from where the car actually is, not from its last stop.
                npcReplanClock = .6f;
                if (FindNpcTarget(travelFloor, RouteLateralX, true, out int floor, out int stop, out float lane))
                {
                    npcTargetFloor = floor;
                    npcTargetStop = stop;
                    npcTargetLaneX = lane;
                }
            }
            Vector2 position = ShaftRoutePosition;
            if ((position - npcStallAnchor).sqrMagnitude > .2f)
            {
                npcStallAnchor = position;
                npcStallClock = 0f;
                return;
            }
            npcStallClock += dt;
            if (npcStallClock < .9f) return;
            npcStallClock = 0f;
            UnstickNpc();
        }

        void UnstickNpc()
        {
            if (railRiding)
            {
                // Parked on a rail: take whichever track is closest.
                pendingTrackDirection = railFloor >= MaxTravelFloor ? -1 : railFloor <= MinTravelFloor ? 1
                    : npcTargetFloor >= railFloor ? 1 : -1;
                return;
            }
            // Blocked in the shaft (usually by the other car): change lane and
            // pick a fresh target in the other direction.
            if (Match != null && OnMainShaft(RouteLateralX))
                Match.RequestTrack(this, Match.TrackNumber(this) == 1 ? 1 : -1);
            RetargetNpcAfterCollision();
        }

        // Best stop for the CPU, measured from a floor/x position. While moving, the
        // landing it just left is skipped for a moment so it does not bounce back.
        bool FindNpcTarget(float fromFloor, float fromX, bool moving, out int floor, out int stop, out float laneX)
        {
            floor = -1;
            stop = CenterStop;
            laneX = float.NaN;
            float best = float.MaxValue;
            foreach (Rider rider in round.Riders)
            {
                int riderFloor, riderStop;
                float riderLane = float.NaN;
                if (round.Owns(rider)) { riderFloor = rider.Destination; riderStop = rider.DestinationStop; }
                else if (round.IsQueuedAtStop(rider) && round.HasCapacityFor(rider))
                {
                    riderFloor = rider.Origin; riderStop = rider.OriginStop;
                    if (riderStop == CenterStop) riderLane = CentreQueueLaneX(rider);
                }
                else continue;
                // Already docked here: skip, unless the rider waits in the other lane.
                bool dockedHere = riderFloor == round.Floor && riderStop == round.Stop
                    && (float.IsNaN(riderLane) || AtPickupLane(rider))
                    && (!moving || Time.time - lastDepartureTime < 1.5f);
                if (riderFloor < MinTravelFloor || riderFloor > MaxTravelFloor || dockedHere) continue;
                float targetX = !float.IsNaN(riderLane) ? riderLane
                    : riderStop == CenterStop ? NearestShaftX(fromX) : StopWorldX(riderStop);
                float cost = Mathf.Abs(riderFloor - fromFloor) + Mathf.Abs(targetX - fromX) / 11f;
                // Delivering riders already aboard pays first.
                if (round.Owns(rider)) cost -= .4f;
                if (rider.IsVip && !rider.Boarded) cost -= 3f;
                if (cost >= best) continue;
                best = cost;
                floor = riderFloor;
                stop = riderStop;
                laneX = riderLane;
            }
            return floor >= 0;
        }
    }
}
