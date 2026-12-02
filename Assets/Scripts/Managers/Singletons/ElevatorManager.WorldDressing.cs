using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ElevatorMatchType = CrazyElevator.Match.ElevatorMatch;

namespace CrazyElevator.Managers
{
    // Per-world dressing for the shaft view (presentation only, no colliders):
    //   - a themed topper on each car (office pulley, candy cherry, submarine
    //     periscope, mossy mushroom roof, space dish and thruster),
    //   - decorations along the floor rails and guide rails of the active floors,
    //   - drifting ambient particles (dust, sprinkles, bubbles, fireflies, stars).
    // Rebuilt only when the round's world or floors change. Toggle on Player Elevator.
    public sealed partial class ElevatorManager
    {
        [SerializeField, Tooltip("Themed car toppers, rail decorations and ambient particles per world.")]
        bool worldDressing = true;

        Transform carTopper;
        int carTopperDimension = int.MinValue;
        readonly List<(Transform part, Vector3 axis)> topperSpinners = new List<(Transform, Vector3)>();
        Transform topperNeedle;
        readonly List<Transform> topperBobbers = new List<Transform>();
        Transform topperFlame;

        Transform shaftDressing;
        int shaftDressingKey = int.MinValue;
        readonly List<(Transform part, Quaternion rest)> dressingSwayers = new List<(Transform, Quaternion)>();
        ParticleSystem ambientParticles;
        Material ambientMaterial;

        static readonly Color Brass = new Color32(218, 170, 69, 255);
        static readonly Color SteelDark = new Color32(58, 66, 84, 255);
        static readonly Color CandyRed = new Color32(232, 52, 92, 255);
        static readonly Color CandyPink = new Color32(255, 140, 200, 255);
        static readonly Color Frosting = new Color32(255, 246, 250, 255);
        static readonly Color Mint = new Color32(130, 236, 200, 255);
        static readonly Color SubYellow = new Color32(255, 204, 64, 255);
        static readonly Color Seaweed = new Color32(64, 168, 96, 255);
        static readonly Color CoralOrange = new Color32(255, 128, 96, 255);
        static readonly Color Moss = new Color32(96, 168, 88, 255);
        static readonly Color MushroomRed = new Color32(222, 72, 64, 255);
        static readonly Color Stem = new Color32(246, 232, 204, 255);
        static readonly Color SpaceSilver = new Color32(200, 208, 228, 255);
        static readonly Color SpaceViolet = new Color32(170, 128, 255, 255);
        static readonly Color Flame = new Color32(255, 170, 60, 255);

        void SyncWorldDressing(float dt)
        {
            int dimension = worldDressing && round != null && !MenuManager.TutorialActive ? round.ActiveDimension : -1;
            if (exteriorCar != null && dimension != carTopperDimension) RebuildCarTopper(dimension);
            if (WorldOwner == this && exteriorCar != null && exteriorCar.parent != null)
            {
                int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
                int key = dimension < 0 ? -1 : roundNumber * 10000 + dimension * 100 + round.MinFloor * 3 + round.MaxFloor;
                if (key != shaftDressingKey) RebuildShaftDressing(dimension);
            }
            AnimateWorldDressing(dt);
        }

        Transform Deco(string name, PrimitiveType kind, Vector3 position, Vector3 size, Color colour,
            Transform parent, Vector3 euler = default)
        {
            Transform part = Shape(name, kind, position, size, colour, parent);
            part.localEulerAngles = euler;
            part.gameObject.layer = ExteriorLayer;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            Renderer renderer = part.GetComponent<Renderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return part;
        }

        // ---------- Car topper ----------
        void RebuildCarTopper(int dimension)
        {
            carTopperDimension = dimension;
            topperSpinners.Clear();
            topperBobbers.Clear();
            topperFlame = null;
            topperNeedle = null;
            if (carTopper != null) Destroy(carTopper.gameObject);
            carTopper = null;
            if (dimension < 0) return;

            carTopper = new GameObject("World car topper").transform;
            carTopper.gameObject.layer = ExteriorLayer;
            carTopper.SetParent(exteriorCar, false);
            // Work in the car's local space, from its cabin bounds.
            float scaleX = Mathf.Max(.01f, Mathf.Abs(exteriorCar.lossyScale.x));
            float scaleY = Mathf.Max(.01f, Mathf.Abs(exteriorCar.lossyScale.y));
            float halfWidth = exteriorCollisionHalfSize.x / scaleX;
            float halfHeight = exteriorCollisionHalfSize.y / scaleY;
            Vector3 centre = exteriorCollisionCenterOffset;
            carTopper.localPosition = new Vector3(centre.x, centre.y + halfHeight, centre.z);
            // u: one "unit" that scales with the cabin so toppers fit any cabin art.
            float u = halfWidth * .28f;
            Transform t = carTopper;
            switch (dimension)
            {
                case 0: // Office: brass pulley on a cable and a floor-dial
                    Deco("Pulley mount", PrimitiveType.Cube, new Vector3(0, u * .35f, 0), new Vector3(u * 2.2f, u * .7f, u * 1.4f), SteelDark, t);
                    topperSpinners.Add((Deco("Pulley wheel", PrimitiveType.Cylinder, new Vector3(0, u * 1.35f, 0),
                        new Vector3(u * 1.6f, u * .22f, u * 1.6f), Brass, t, new Vector3(90, 0, 0)), Vector3.up));
                    Deco("Pulley hub", PrimitiveType.Cylinder, new Vector3(0, u * 1.35f, -u * .25f),
                        new Vector3(u * .5f, u * .1f, u * .5f), SteelDark, t, new Vector3(90, 0, 0));
                    Deco("Cable", PrimitiveType.Cylinder, new Vector3(0, u * 4.2f, 0), new Vector3(u * .12f, u * 2.8f, u * .12f), SteelDark, t);
                    Deco("Dial", PrimitiveType.Cylinder, new Vector3(-halfWidth * .62f, u * .45f, -u * .4f),
                        new Vector3(u * 1.1f, u * .08f, u * 1.1f), Frosting, t, new Vector3(90, 0, 0));
                    topperNeedle = Deco("Dial needle", PrimitiveType.Cube, new Vector3(-halfWidth * .62f, u * .45f, -u * .5f),
                        new Vector3(u * .08f, u * .9f, u * .05f), CandyRed, t);
                    break;
                case 1: // Candy: frosting drips, candy-cane antennas, a cherry on top
                    for (int i = -3; i <= 3; i++)
                        Deco("Frosting drop " + i, PrimitiveType.Sphere, new Vector3(i * halfWidth * .3f, -u * .1f, -u * .9f),
                            new Vector3(u * .9f, u * (i % 2 == 0 ? 1.1f : .75f), u * .8f), i % 2 == 0 ? Frosting : CandyPink, t);
                    Deco("Frosting cap", PrimitiveType.Sphere, new Vector3(0, u * .2f, 0), new Vector3(halfWidth * 2.1f, u * .9f, u * 2.6f), Frosting, t);
                    for (int side = -1; side <= 1; side += 2)
                        for (int s = 0; s < 4; s++)
                            Deco("Candy cane " + side + " " + s, PrimitiveType.Cylinder,
                                new Vector3(side * halfWidth * .72f, u * (.6f + s * .55f), 0),
                                new Vector3(u * .32f, u * .27f, u * .32f), s % 2 == 0 ? CandyRed : Frosting, t);
                    topperBobbers.Add(Deco("Cherry", PrimitiveType.Sphere, new Vector3(0, u * 1.25f, 0), Vector3.one * u * 1.25f, CandyRed, t));
                    Deco("Cherry stem", PrimitiveType.Cylinder, new Vector3(u * .25f, u * 2.15f, 0), new Vector3(u * .1f, u * .45f, u * .1f), Seaweed, t, new Vector3(0, 0, -25));
                    break;
                case 2: // Underwater: a little submarine conning tower and periscope
                    Deco("Conning tower", PrimitiveType.Capsule, new Vector3(0, u * .7f, 0), new Vector3(u * 2.2f, u * .9f, u * 1.4f), SubYellow, t, new Vector3(0, 0, 90));
                    Deco("Periscope", PrimitiveType.Cylinder, new Vector3(u * .5f, u * 2.1f, 0), new Vector3(u * .28f, u * .9f, u * .28f), SteelDark, t);
                    Deco("Periscope head", PrimitiveType.Cube, new Vector3(u * .25f, u * 2.95f, 0), new Vector3(u * .8f, u * .4f, u * .4f), SteelDark, t);
                    Deco("Periscope lens", PrimitiveType.Sphere, new Vector3(-u * .15f, u * 2.95f, 0), Vector3.one * u * .32f, Mint, t);
                    for (int side = -1; side <= 1; side += 2)
                        Deco("Porthole " + side, PrimitiveType.Cylinder, new Vector3(side * u * .9f, u * .75f, -u * .7f),
                            new Vector3(u * .55f, u * .06f, u * .55f), Mint, t, new Vector3(90, 0, 0));
                    topperSpinners.Add((Deco("Propeller", PrimitiveType.Cube, new Vector3(halfWidth * .95f, -u * .2f, 0),
                        new Vector3(u * .15f, u * 1.6f, u * .4f), SubYellow, t), Vector3.right));
                    break;
                case 3: // Forest: a mossy roof with mushrooms and sprouts
                    for (int i = -2; i <= 2; i++)
                        Deco("Moss " + i, PrimitiveType.Sphere, new Vector3(i * halfWidth * .38f, u * .1f, 0),
                            new Vector3(u * 2f, u * .8f, u * 2.2f), Moss, t);
                    float[] caps = { -.55f, .1f, .62f };
                    for (int i = 0; i < caps.Length; i++)
                    {
                        float h = i == 1 ? 1.5f : 1f;
                        Vector3 foot = new Vector3(caps[i] * halfWidth, u * .5f, 0);
                        Deco("Mushroom stem " + i, PrimitiveType.Cylinder, foot + Vector3.up * u * .4f * h,
                            new Vector3(u * .35f, u * .4f * h, u * .35f), Stem, t);
                        Transform cap = Deco("Mushroom cap " + i, PrimitiveType.Sphere, foot + Vector3.up * u * .95f * h,
                            new Vector3(u * 1.2f * h, u * .6f * h, u * 1.2f * h), MushroomRed, t);
                        topperBobbers.Add(cap);
                        Deco("Mushroom spot " + i, PrimitiveType.Sphere, foot + new Vector3(u * .25f * h, u * 1.1f * h, -u * .35f * h),
                            Vector3.one * u * .22f * h, Frosting, t);
                    }
                    Deco("Sprout", PrimitiveType.Capsule, new Vector3(-halfWidth * .15f, u * .9f, u * .3f), new Vector3(u * .3f, u * .55f, u * .12f), Seaweed, t, new Vector3(0, 0, 30));
                    break;
                case 4: // Space: radar dish, blinking antenna, fins and a thruster
                    Transform dishPivot = new GameObject("Radar pivot").transform;
                    dishPivot.SetParent(t, false);
                    dishPivot.localPosition = new Vector3(-u * .6f, u * 1.1f, 0);
                    Deco("Radar dish", PrimitiveType.Sphere, Vector3.zero, new Vector3(u * 1.8f, u * .45f, u * 1.8f),
                        SpaceSilver, dishPivot, new Vector3(-35, 0, 0));
                    topperSpinners.Add((dishPivot, Vector3.up));
                    Deco("Dish post", PrimitiveType.Cylinder, new Vector3(-u * .6f, u * .45f, 0), new Vector3(u * .2f, u * .45f, u * .2f), SteelDark, t);
                    Deco("Antenna", PrimitiveType.Cylinder, new Vector3(u * 1.1f, u * 1.2f, 0), new Vector3(u * .08f, u * 1.2f, u * .08f), SpaceSilver, t);
                    topperBobbers.Add(Deco("Antenna light", PrimitiveType.Sphere, new Vector3(u * 1.1f, u * 2.5f, 0), Vector3.one * u * .4f, SpaceViolet, t));
                    float bottom = -halfHeight * 2f;
                    for (int side = -1; side <= 1; side += 2)
                        Deco("Fin " + side, PrimitiveType.Cube, new Vector3(side * halfWidth * 1.05f, bottom + u * .9f, 0),
                            new Vector3(u * .35f, u * 2.2f, u * 1.4f), SpaceViolet, t, new Vector3(0, 0, side * -22f));
                    topperFlame = Deco("Thruster flame", PrimitiveType.Sphere, new Vector3(0, bottom - u * .9f, 0),
                        new Vector3(u * 1.2f, u * 1.8f, u * 1.2f), Flame, t);
                    Deco("Thruster nozzle", PrimitiveType.Cylinder, new Vector3(0, bottom - u * .1f, 0),
                        new Vector3(u * 1.3f, u * .25f, u * 1.3f), SteelDark, t);
                    break;
            }
        }

        // ---------- Shaft and rail dressing ----------
        void RebuildShaftDressing(int dimension)
        {
            int dressingRound = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
            shaftDressingKey = dimension < 0 ? -1 : dressingRound * 10000 + dimension * 100 + round.MinFloor * 3 + round.MaxFloor;
            dressingSwayers.Clear();
            if (shaftDressing != null) Destroy(shaftDressing.gameObject);
            shaftDressing = null;
            if (ambientParticles != null) Destroy(ambientParticles.gameObject);
            ambientParticles = null;
            if (dimension < 0) return;

            Transform world = exteriorCar.parent;
            shaftDressing = new GameObject("World shaft dressing").transform;
            shaftDressing.gameObject.layer = ExteriorLayer;
            shaftDressing.SetParent(world, false);
            float centre = ElevatorMatchType.ShaftCenterX;
            // Props stand behind the rails and waiting riders, so they never hide gameplay.
            const float z = 1.2f;

            for (int floor = round.MinFloor; floor <= round.MaxFloor; floor++)
            {
                float y = floor * ShaftFloorHeight;
                float left = centre - GroundTrackSpan - 2.4f, right = centre + GroundTrackSpan + 2.4f;
                for (int side = -1; side <= 1; side += 2)
                    DressRailEnd(dimension, new Vector3(side < 0 ? left : right, y, z), side, floor);
                // Between the inner and outer side stops, clear of tracks and queues.
                for (int side = -1; side <= 1; side += 2)
                    DressStop(dimension, new Vector3(centre + side * 14f, y, z), floor * 7 + side);
            }
            DressGuideRails(world, dimension);
            CreateAmbientParticles(world, dimension);
        }

        // Ends of each floor rail: a bigger landmark per world.
        void DressRailEnd(int dimension, Vector3 at, int side, int seed)
        {
            Transform p = shaftDressing;
            switch (dimension)
            {
                case 0: // Potted plant
                    Deco("Plant pot", PrimitiveType.Cylinder, at + new Vector3(0, .55f, 0), new Vector3(1.1f, .55f, 1.1f), new Color32(176, 104, 68, 255), p);
                    for (int i = 0; i < 3; i++)
                        dressingSwayers.Add(Sway(Deco("Plant leaf", PrimitiveType.Sphere, at + new Vector3((i - 1) * .45f, 1.6f + (i % 2) * .5f, 0),
                            new Vector3(.75f, 1.1f, .4f), Moss, p, new Vector3(0, 0, (i - 1) * 25f))));
                    break;
                case 1: // Gumdrop stack
                    for (int i = 0; i < 3; i++)
                        Deco("Gumdrop", PrimitiveType.Sphere, at + new Vector3(0, .45f + i * .75f, 0), new Vector3(1.2f - i * .25f, .8f, 1.2f - i * .25f),
                            i == 0 ? CandyPink : i == 1 ? Mint : SubYellow, p);
                    break;
                case 2: // Seaweed that sways, with coral
                    for (int i = 0; i < 4; i++)
                        dressingSwayers.Add(Sway(Deco("Seaweed", PrimitiveType.Capsule, at + new Vector3((i - 1.5f) * .35f, 1.2f + (i % 2) * .4f, 0),
                            new Vector3(.25f, 1.3f + (i % 2) * .4f, .25f), Seaweed, p)));
                    Deco("Coral", PrimitiveType.Sphere, at + new Vector3(side * -.9f, .45f, 0), new Vector3(.9f, .9f, .9f), CoralOrange, p);
                    Deco("Coral bud", PrimitiveType.Sphere, at + new Vector3(side * -1.3f, .9f, 0), Vector3.one * .5f, CoralOrange, p);
                    break;
                case 3: // Flowers
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 stem = at + new Vector3((i - 1) * .55f, .6f + (i % 2) * .3f, 0);
                        Deco("Flower stem", PrimitiveType.Cylinder, stem, new Vector3(.08f, .6f + (i % 2) * .3f, .08f), Seaweed, p);
                        dressingSwayers.Add(Sway(Deco("Flower", PrimitiveType.Sphere, stem + Vector3.up * (.65f + (i % 2) * .3f),
                            new Vector3(.55f, .55f, .25f), i == 1 ? CandyPink : new Color32(250, 230, 120, 255), p)));
                    }
                    break;
                case 4: // A ringed planet
                    dressingSwayers.Add(Sway(Deco("Planet", PrimitiveType.Sphere, at + new Vector3(0, 1.6f, 0), Vector3.one * 1.4f,
                        seed % 2 == 0 ? new Color32(255, 160, 120, 255) : new Color32(120, 200, 255, 255), p)));
                    Deco("Planet ring", PrimitiveType.Cylinder, at + new Vector3(0, 1.6f, 0), new Vector3(2.4f, .03f, 2.4f), SpaceSilver, p, new Vector3(18, 0, 14));
                    break;
            }
        }

        // Side stops: small markers that tell the worlds apart at a glance.
        void DressStop(int dimension, Vector3 at, int seed)
        {
            Transform p = shaftDressing;
            switch (dimension)
            {
                case 0: // Warm wall lamp
                    Deco("Lamp bracket", PrimitiveType.Cube, at + new Vector3(0, 4.2f, .4f), new Vector3(.18f, .5f, .18f), SteelDark, p);
                    Deco("Lamp", PrimitiveType.Sphere, at + new Vector3(0, 3.85f, .3f), new Vector3(.55f, .4f, .55f), new Color32(255, 226, 150, 255), p);
                    break;
                case 1: // Lollipop
                    Deco("Lollipop stick", PrimitiveType.Cylinder, at + new Vector3(0, 1.1f, .3f), new Vector3(.1f, 1.1f, .1f), Frosting, p);
                    dressingSwayers.Add(Sway(Deco("Lollipop", PrimitiveType.Cylinder, at + new Vector3(0, 2.5f, .3f), new Vector3(1.1f, .06f, 1.1f),
                        seed % 2 == 0 ? CandyPink : Mint, p, new Vector3(90, 0, 0))));
                    Deco("Lollipop swirl", PrimitiveType.Cylinder, at + new Vector3(0, 2.5f, .22f), new Vector3(.55f, .07f, .55f), Frosting, p, new Vector3(90, 0, 0));
                    break;
                case 2: // Starfish on the landing
                    for (int arm = 0; arm < 5; arm++)
                        Deco("Starfish arm", PrimitiveType.Capsule, at + new Vector3(0, .25f, .2f), new Vector3(.18f, .32f, .1f), CoralOrange, p,
                            new Vector3(0, 0, arm * 72f + seed * 13f));
                    break;
                case 3: // Tiny mushroom
                    Deco("Mushroom stem", PrimitiveType.Cylinder, at + new Vector3(0, .35f, .3f), new Vector3(.25f, .35f, .25f), Stem, p);
                    dressingSwayers.Add(Sway(Deco("Mushroom cap", PrimitiveType.Sphere, at + new Vector3(0, .8f, .3f), new Vector3(.8f, .4f, .8f), MushroomRed, p)));
                    break;
                case 4: // Glowing beacon
                    Deco("Beacon post", PrimitiveType.Cylinder, at + new Vector3(0, .4f, .3f), new Vector3(.14f, .4f, .14f), SpaceSilver, p);
                    dressingSwayers.Add(Sway(Deco("Beacon", PrimitiveType.Sphere, at + new Vector3(0, .95f, .3f), Vector3.one * .4f, SpaceViolet, p)));
                    break;
            }
        }

        // Rings, stripes, vines or barnacles along the vertical guide rails.
        void DressGuideRails(Transform world, int dimension)
        {
            var rails = new List<Transform>();
            Transform duel = world.Find("Duel guide rails");
            if (duel != null && duel.gameObject.activeInHierarchy)
                foreach (Transform rail in duel) rails.Add(rail);
            foreach (string name in new[] { "Left guide rail", "Right guide rail" })
            {
                Transform rail = world.Find(name);
                if (rail != null && rail.gameObject.activeInHierarchy) rails.Add(rail);
            }
            float bottom = round.MinFloor * ShaftFloorHeight, top = round.MaxFloor * ShaftFloorHeight;
            float spacing = dimension == 1 ? 1.4f : dimension == 3 ? 1.1f : 2.6f;
            float railZ = 0f;
            foreach (Transform rail in rails)
            {
                Vector3 local = world.InverseTransformPoint(rail.position);
                railZ = local.z;
                int index = 0;
                for (float y = bottom + .6f; y <= top + .2f; y += spacing, index++)
                    DecorateRailPoint(dimension, new Vector3(local.x, y, local.z - .25f), index);
            }
            DressSideTracks(world, dimension, spacing, railZ);
        }

        // Side tracks get the same decoration as the centre shafts, following
        // their curve, so every track in a world shares one look.
        void DressSideTracks(Transform world, int dimension, float spacing, float railZ)
        {
            int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
            for (int i = 0; i < SideTracks.Length; i++)
            {
                if (!SideTrackEnabledInRound(i, roundNumber)) continue;
                SideTrack track = SideTracks[i];
                float bottomFloor = Mathf.Max(track.Bottom, round.MinFloor);
                float topFloor = Mathf.Min(track.Top, round.MaxFloor);
                if (topFloor <= bottomFloor) continue;
                int index = 0;
                for (float y = bottomFloor * ShaftFloorHeight + .6f; y <= topFloor * ShaftFloorHeight + .2f; y += spacing, index++)
                {
                    float x = SideTrackXAt(i, track, y / ShaftFloorHeight);
                    DecorateRailPoint(dimension, new Vector3(x, y, railZ - .25f), index);
                }
            }
        }

        void DecorateRailPoint(int dimension, Vector3 at, int index)
        {
                    switch (dimension)
                    {
                        case 0:
                            Deco("Rail rivet", PrimitiveType.Cube, at, new Vector3(.55f, .22f, .3f), Brass, shaftDressing);
                            break;
                        case 1:
                            Deco("Candy stripe", PrimitiveType.Cylinder, at, new Vector3(.62f, .32f, .62f), index % 2 == 0 ? CandyRed : Frosting, shaftDressing);
                            break;
                        case 2:
                            if (index % 2 == 0)
                                Deco("Barnacle", PrimitiveType.Sphere, at + Vector3.right * (index % 4 == 0 ? .25f : -.25f), Vector3.one * .38f, new Color32(220, 214, 196, 255), shaftDressing);
                            break;
                        case 3:
                            float twist = Mathf.Sin(index * 1.3f) * .35f;
                            Deco("Vine leaf", PrimitiveType.Sphere, at + Vector3.right * twist, new Vector3(.42f, .26f, .2f), Moss, shaftDressing,
                                new Vector3(0, 0, twist > 0 ? -30f : 30f));
                            break;
                        case 4:
                            Deco("Neon dot", PrimitiveType.Sphere, at, Vector3.one * .26f, index % 2 == 0 ? SpaceViolet : new Color32(120, 220, 255, 255), shaftDressing);
                            break;
                    }
        }

        // ---------- Ambient particles ----------
        void CreateAmbientParticles(Transform world, int dimension)
        {
            var visual = new GameObject("World ambient particles");
            visual.SetActive(false);
            visual.layer = ExteriorLayer;
            visual.transform.SetParent(world, false);
            float bottom = round.MinFloor * ShaftFloorHeight, top = round.MaxFloor * ShaftFloorHeight + 6f;
            visual.transform.localPosition = new Vector3(ElevatorMatchType.ShaftCenterX, (bottom + top) * .5f, 1.5f);
            var particles = visual.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 220;
            main.prewarm = true;

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(GroundTrackSpan * 2f + 12f, top - bottom + 6f, 3f);

            var emission = particles.emission;
            var noise = particles.noise;
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .25f), new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            switch (dimension)
            {
                case 0: // Dust motes in office light
                    main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
                    main.startSize = new ParticleSystem.MinMaxCurve(.15f, .35f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(.1f, .4f);
                    main.startColor = new Color(1f, .93f, .78f, .35f);
                    emission.rateOverTime = 7f;
                    noise.enabled = true; noise.strength = .25f; noise.frequency = .2f;
                    break;
                case 1: // Falling sprinkles
                    main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
                    main.startSize = new ParticleSystem.MinMaxCurve(.25f, .45f);
                    main.startSpeed = 0f;
                    main.gravityModifier = .025f;
                    main.startColor = new ParticleSystem.MinMaxGradient(CandyPink, Mint);
                    emission.rateOverTime = 12f;
                    noise.enabled = true; noise.strength = .4f; noise.frequency = .3f;
                    break;
                case 2: // Rising bubbles
                    main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
                    main.startSize = new ParticleSystem.MinMaxCurve(.25f, .8f);
                    main.startSpeed = 0f;
                    main.gravityModifier = -.06f;
                    main.startColor = new Color(.78f, .97f, 1f, .5f);
                    emission.rateOverTime = 16f;
                    noise.enabled = true; noise.strength = .5f; noise.frequency = .5f;
                    break;
                case 3: // Wandering fireflies
                    main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 6f);
                    main.startSize = new ParticleSystem.MinMaxCurve(.3f, .55f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, .6f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(.85f, 1f, .45f, .9f), new Color(1f, .86f, .4f, .9f));
                    emission.rateOverTime = 9f;
                    noise.enabled = true; noise.strength = 1.2f; noise.frequency = .35f;
                    break;
                case 4: // Twinkling stars
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(.15f, .4f);
                    main.startSpeed = 0f;
                    main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(.8f, .72f, 1f, 1f));
                    emission.rateOverTime = 18f;
                    break;
            }
            var particleRenderer = particles.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            ambientMaterial ??= CreateJuiceMaterial("Ambient world particles", true);
            if (ambientMaterial != null) particleRenderer.sharedMaterial = ambientMaterial;
            visual.SetActive(true);
            ambientParticles = particles;
        }

        static (Transform, Quaternion) Sway(Transform part) => (part, part.localRotation);

        // ---------- Idle motion ----------
        void AnimateWorldDressing(float dt)
        {
            float time = Time.time;
            float speed = ShaftRouteVelocity.magnitude;
            for (int i = 0; i < topperSpinners.Count; i++)
            {
                var (spin, axis) = topperSpinners[i];
                if (spin == null) continue;
                // Office pulley turns with travel; radar dishes and propellers keep spinning.
                float rate = carTopperDimension == 0 ? travelVelocity * 300f : 90f + speed * 12f;
                spin.Rotate(axis, rate * dt, Space.Self);
            }
            // The office dial points at the current floor of the four.
            if (topperNeedle != null && round != null)
            {
                float span = Mathf.Max(1f, round.MaxFloor - round.MinFloor);
                float sweep = Mathf.Lerp(70f, -70f, Mathf.Clamp01((travelFloor - round.MinFloor) / span));
                topperNeedle.localRotation = Quaternion.Euler(0f, 0f, sweep);
            }
            for (int i = 0; i < topperBobbers.Count; i++)
            {
                Transform bob = topperBobbers[i];
                if (bob == null) continue;
                bob.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(time * 3.1f + i) * 8f);
            }
            if (topperFlame != null)
            {
                float thrust = Mathf.Clamp01(speed / 18f);
                float flicker = 1f + .15f * Mathf.Sin(time * 37f);
                topperFlame.gameObject.SetActive(thrust > .05f || MovingInShaft);
                Vector3 scale = topperFlame.localScale;
                scale.y = scale.x * (.8f + 1.2f * thrust) * flicker;
                topperFlame.localScale = scale;
            }
            for (int i = 0; i < dressingSwayers.Count; i++)
            {
                var (sway, rest) = dressingSwayers[i];
                if (sway == null) continue;
                sway.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(time * 1.6f + i * .9f) * 9f) * rest;
            }
        }

        void ReleaseWorldDressing()
        {
            if (ambientMaterial != null) Destroy(ambientMaterial);
        }
    }
}
