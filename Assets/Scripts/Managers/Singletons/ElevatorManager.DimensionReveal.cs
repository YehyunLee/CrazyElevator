using CrazyElevator.Shared;
using UnityEngine;

namespace CrazyElevator.Managers
{
    public sealed partial class ElevatorManager
    {
        public const float DimensionRevealConfirmDelay = .85f;
        bool dimensionRevealConfirmClicked;
        const float DimensionDoorCloseSeconds = .85f;
        enum PreRoundRevealStep { Dimension, RoundUnlocks }
        bool dimensionRevealActive;
        PreRoundRevealStep preRoundRevealStep;
        float dimensionRevealTime;
        int dimensionRevealIndex = -1;
        Phase dimensionResumePhase;
        float dimensionResumePhaseTime;
        float dimensionResumeDoors;

        public bool DimensionRevealActive => dimensionRevealActive;
        public int DimensionRevealIndex => dimensionRevealIndex;
        public static WorldBand DimensionWorld(int index)
        {
            return (WorldBand)Mathf.Clamp(index, 0, ElevatorRound.Dimensions - 1);
        }

        public void BeginDimensionReveal(int index)
        {
            index = Mathf.Clamp(index, 0, ElevatorRound.Dimensions - 1);
            if (dimensionRevealActive) return;
            preRoundRevealStep = PreRoundRevealStep.Dimension;
            dimensionRevealIndex = index;
            dimensionRevealTime = 0f;
            dimensionRevealConfirmClicked = false;
            dimensionResumePhase = phase;
            dimensionResumePhaseTime = phaseTime;
            dimensionResumeDoors = doors;
            dimensionRevealActive = true;
            MarkDimensionPassengersIntroduced(index);
            // One camera pair serves the shared preview in a local duel.
            if (Match == null) SfxManager.Instance?.PlayWorldSelected();
            if (Match == null || Seat == 0)
            {
                PrepareDimensionPreview(DimensionWorld(index));
                PrepareDimensionLineup(DimensionWorld(index));
            }
            notice = "ROUND " + (session != null ? session.RoundNumber : 1)
                + ": " + DimensionIntroTitle(DimensionWorld(index));
        }

        public bool BeginRoundUnlockReveal()
        {
            if (!dimensionRevealActive || preRoundRevealStep != PreRoundRevealStep.Dimension) return false;
            int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
            if (roundNumber <= 1) return false;

            preRoundRevealStep = PreRoundRevealStep.RoundUnlocks;
            dimensionRevealTime = 0f;
            dimensionRevealConfirmClicked = false;
            ClearEncounterPreviewModel();
            ClearDimensionLineup();
            notice = "ROUND " + roundNumber + ": NEW CHALLENGES";
            return true;
        }

        void MarkDimensionPassengersIntroduced(int index)
        {
            // Cover the world's roster here so its round can run uninterrupted.
            completedWorldTutorials[Seat].Add(DimensionWorld(index));
            if (round == null) return;
            foreach (var rider in round.Riders)
                if (rider != null && !string.IsNullOrEmpty(rider.Kind)
                    && rider.Origin / ElevatorRound.FloorsPerDimension == index)
                    completedPassengerTutorials[Seat].Add(rider.Kind);
        }

        public void FinishDimensionReveal()
        {
            if (!dimensionRevealActive) return;
            dimensionRevealActive = false;
            phase = dimensionResumePhase;
            phaseTime = dimensionResumePhaseTime;
            doors = dimensionResumeDoors;
            SetDoors(doors);
            ClearEncounterPreviewModel();
            ClearDimensionLineup();
            dimensionRevealIndex = -1;
            dimensionRevealTime = 0f;
            dimensionRevealConfirmClicked = false;
            preRoundRevealStep = PreRoundRevealStep.Dimension;
            if (Match == null && !MenuManager.BeginRoundPassengerIntroduction(this, null))
                BeginRoundCountdown();
        }

        public void ResetDimensionReveal()
        {
            dimensionRevealActive = false;
            dimensionRevealIndex = -1;
            dimensionRevealTime = 0f;
            dimensionRevealConfirmClicked = false;
            preRoundRevealStep = PreRoundRevealStep.Dimension;
            ClearEncounterPreviewModel();
            ClearDimensionLineup();
        }

        void TickDimensionReveal(float dt)
        {
            if (paused || MenuManager.IsOpen || Match != null && Match.Paused) return;
            dimensionRevealTime += Mathf.Max(0f, dt);
            if (preRoundRevealStep == PreRoundRevealStep.Dimension)
            {
                AnimateDimensionLineup(dimensionRevealTime);
                float close = Mathf.Clamp01(dimensionRevealTime / DimensionDoorCloseSeconds);
                SetDoors(Mathf.Lerp(dimensionResumeDoors, 0f, close));
            }
            // ElevatorMatch ends the shared preview for both cars together.
            if (Match == null && dimensionRevealTime >= DimensionRevealConfirmDelay
                && DimensionRevealConfirmed)
            {
                if (preRoundRevealStep == PreRoundRevealStep.Dimension && BeginRoundUnlockReveal()) return;
                FinishDimensionReveal();
            }
        }

        public bool DimensionRevealConfirmed => dimensionRevealConfirmClicked
            || (!IsNpc && SeatControls.ConfirmPressed) || CrazyElevator.Trailer.TrailerHooks.Active;

        const int LineupSlots = 3;
        const float LineupSlotWidth = 5.6f;
        const float LineupSlotHeight = 3.15f;
        Transform dimensionLineupStage;
        Camera dimensionLineupCamera;
        RenderTexture dimensionLineupTexture;
        readonly Transform[] dimensionLineupSlots = new Transform[LineupSlots];
        readonly Transform[] dimensionHazardModels = new Transform[LineupSlots];
        readonly Transform[] dimensionDemoSubjects = new Transform[LineupSlots];
        readonly StarfishImpairmentView[] dimensionRustGauges = new StarfishImpairmentView[LineupSlots];

        enum HazardDemo { Scanner, Monster, Tornado, Syrup, Current, Rust, Vines, Gravity, Ufo }

        public static string DimensionIntroTitle(WorldBand world) => world == WorldBand.Office ? "OFFICE"
            : world == WorldBand.Candy ? "COTTON CANDY" : world == WorldBand.Water ? "UNDERWATER"
            : world == WorldBand.Forest ? "MYSTICAL FOREST" : "SPACE";

        public static Color DimensionIntroAccent(WorldBand world) => world == WorldBand.Office
            ? new Color32(98, 132, 178, 255) : world == WorldBand.Candy
                ? new Color32(236, 118, 188, 255) : world == WorldBand.Water
                ? new Color32(48, 196, 210, 255) : world == WorldBand.Forest
                ? new Color32(145, 204, 144, 255) : new Color32(174, 143, 242, 255);

        (HazardDemo Effect, string Name, string Caption, GameObject Prefab)[] DimensionHazards(WorldBand world)
        {
            var monster = (HazardDemo.Monster, "MONSTER", "Knocks you back", sceneView.monster);
            var tornado = (HazardDemo.Tornado, "TORNADO", "Spins and flings you", sceneView.tornado);
            switch (world)
            {
                case WorldBand.Office:
                    return new[] { (HazardDemo.Scanner, "SECURITY SCAN", "Limits your speed", sceneView.securitySweep),
                        monster, tornado };
                case WorldBand.Candy:
                    return new[] { (HazardDemo.Syrup, "SYRUP", "Sticks and slows you", sceneView.syrupSurge),
                        monster, tornado };
                case WorldBand.Water:
                    return new[] { (HazardDemo.Current, "CURRENT", "Pushes you and adds rust", sceneView.oceanCurrent),
                        (HazardDemo.Rust, "RUST", "Builds up and slows you", impairmentGaugePrefab != null
                            ? impairmentGaugePrefab.gameObject : null), tornado };
                case WorldBand.Forest:
                    return new[] { (HazardDemo.Vines, "VINES", "Catch and shove you", sceneView.forestVineSweep) };
                default:
                    return new[] { (HazardDemo.Gravity, "BLACK HOLE", "Pulls you off course", sceneView.spaceGravitySweep),
                        (HazardDemo.Ufo, "UFO", "Moves a waiting rider", sceneView.spaceGravitySweep) };
            }
        }

        (HazardDemo Effect, string Name, string Caption, GameObject Prefab)[] dimensionHazards;

        void PrepareDimensionLineup(WorldBand world)
        {
            ClearDimensionLineup();
            if (sceneView == null) return;
            dimensionHazards = DimensionHazards(world);
            EnsureDimensionLineup();
            for (int i = 0; i < dimensionHazards.Length; i++)
            {
                var hazard = dimensionHazards[i];
                Transform slot = dimensionLineupSlots[i];
                bool ufo = hazard.Effect == HazardDemo.Ufo;
                GameObject subject = ufo ? FindPassengerTemplate("ALIEN") : sceneView.exteriorCar.gameObject;
                dimensionDemoSubjects[i] = CreatePreviewActor(slot, subject, ufo ? "Waiting rider" : "Elevator",
                    ufo ? .82f : 1.15f, ufo ? 1.15f : 1.9f, model =>
                    {
                        if (!ufo) SetUpPreviewCar(model);
                    });
                if (hazard.Prefab == null) continue;
                dimensionHazardModels[i] = CreatePreviewActor(slot, hazard.Prefab, hazard.Name, 1.65f, 2.4f, model =>
                {
                    if (hazard.Effect == HazardDemo.Gravity || ufo)
                        SetSpacePreviewMode(model.transform, ufo);
                    Transform safeRoute = model.transform.Find("Fairy safe route");
                    if (safeRoute != null) safeRoute.gameObject.SetActive(false);
                    var gauge = model.GetComponent<StarfishImpairmentView>();
                    if (gauge == null) return;
                    model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    gauge.SetSeverity(0);
                    dimensionRustGauges[i] = gauge;
                });
            }
            dimensionLineupCamera.backgroundColor = Color.Lerp(MenuPresentation.Ink, DimensionIntroAccent(world), .22f);
            dimensionLineupCamera.enabled = true;
            AnimateDimensionLineup(0f);
        }

        void AnimateDimensionLineup(float elapsed)
        {
            if (dimensionHazards == null || dimensionLineupCamera == null || !dimensionLineupCamera.enabled) return;
            float time = Mathf.Repeat(elapsed / 3.15f, 1f);
            for (int i = 0; i < dimensionHazards.Length; i++)
                PoseHazardDemo(i, dimensionHazards[i].Effect, time);
        }

        void PoseHazardDemo(int slot, HazardDemo effect, float time)
        {
            Transform subject = dimensionDemoSubjects[slot];
            Transform hazard = dimensionHazardModels[slot];
            float approach = PreviewEase(time, .02f, .36f);
            float hit = PreviewEase(time, .36f, .62f);
            float exit = PreviewEase(time, .64f, .94f);
            float jolt = Mathf.Sin(hit * Mathf.PI);
            Vector3 position = new Vector3(Mathf.Lerp(-1.8f, -.18f, approach), -.28f, -.23f);
            Vector3 hazardPosition = new Vector3(.8f, .1f, .28f);
            Vector3 hazardAngles = Vector3.zero;
            Vector3 hazardScale = Vector3.one;
            float tilt = 0f;
            switch (effect)
            {
                case HazardDemo.Scanner:
                    position.x += hit * .24f + exit * 1.62f;
                    if (hazard != null) PoseScanner(hazard.GetChild(0), time * 10f, jolt);
                    break;
                case HazardDemo.Syrup:
                    position.x += hit * .26f + exit * 1.32f;
                    hazardPosition.x = Mathf.Lerp(.8f, position.x + .30f, hit);
                    hazardScale = new Vector3(1f + .24f * jolt, 1f - .36f * hit, 1f);
                    tilt = -8f * jolt;
                    break;
                case HazardDemo.Monster:
                    hazardPosition.x = .98f - .59f * approach + .45f * hit;
                    hazardAngles.z = 13f * jolt;
                    position.x -= hit * 1.55f;
                    tilt = 25f * jolt;
                    break;
                case HazardDemo.Tornado:
                    hazardAngles.y = time * 720f;
                    hazardPosition.x = .55f + .23f * Mathf.Sin(time * 7f);
                    position += new Vector3(-1.66f * hit, .95f * hit, 0f);
                    tilt = 360f * hit + 18f * exit;
                    break;
                case HazardDemo.Current:
                    hazardPosition.x = .12f + .82f * hit;
                    position += new Vector3(1.78f * hit, -.32f * hit, 0f);
                    tilt = -18f * jolt;
                    if (hazard != null)
                    {
                        PoseCurrentStream(hazard.GetChild(0), "Current upper", 0f, .45f, time * 3f, 0f);
                        PoseCurrentStream(hazard.GetChild(0), "Current lower", 0f, -.44f, time * 3f, 2f);
                    }
                    break;
                case HazardDemo.Rust:
                    position.x += .68f * hit + .45f * exit;
                    hazardPosition = new Vector3(position.x, .76f, -.5f);
                    if (dimensionRustGauges[slot] != null)
                        dimensionRustGauges[slot].SetSeverity(Mathf.Min(3, Mathf.FloorToInt(time * 5f)));
                    break;
                case HazardDemo.Vines:
                    float shove = PreviewEase(time, .53f, .84f);
                    hazardPosition = new Vector3(.54f - .55f * approach + 1.35f * shove, -.05f, -.85f);
                    hazardScale = new Vector3(1f - .48f * jolt, 1f + .40f * jolt, 1f);
                    position.x += 1.85f * shove;
                    tilt = -19f * Mathf.Sin(shove * Mathf.PI);
                    break;
                case HazardDemo.Gravity:
                    float pull = PreviewEase(time, .29f, .84f);
                    position += new Vector3(1.40f * pull, .45f * pull, 0f);
                    tilt = -25f * hit;
                    if (hazard != null)
                    {
                        Transform orbit = hazard.GetChild(0).Find("Orbit");
                        if (orbit != null) orbit.localRotation = Quaternion.Euler(0f, 0f, time * 420f);
                    }
                    break;
                case HazardDemo.Ufo:
                    float lift = PreviewEase(time, .22f, .54f);
                    float transfer = PreviewEase(time, .49f, .83f);
                    position = new Vector3(Mathf.Lerp(-1.32f, 1.24f, transfer),
                        -.92f + lift * 1.52f - .45f * transfer, -.18f);
                    hazardPosition = new Vector3(position.x, .24f + lift * .26f, .15f);
                    hazardAngles.z = -10f * Mathf.Sin(transfer * Mathf.PI);
                    if (hazard != null)
                    {
                        Transform beam = hazard.GetChild(0).Find("UFO/Beam");
                        if (beam != null) beam.gameObject.SetActive(time >= .14f && time <= .88f);
                    }
                    break;
            }

            if (subject != null)
            {
                subject.localPosition = position;
                subject.localRotation = Quaternion.Euler(0f, effect == HazardDemo.Ufo ? 0f : -13f, tilt);
            }
            if (hazard != null)
            {
                hazard.localPosition = hazardPosition;
                hazard.localRotation = Quaternion.Euler(hazardAngles);
                hazard.localScale = hazardScale;
            }
        }

        static float PreviewEase(float time, float from, float to)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, time));

        GameObject FindPassengerTemplate(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return null;
            foreach (PassengerView passenger in sceneView.passengers)
                if (passenger != null && passenger.ResolvedKind == kind) return passenger.gameObject;
            GameObject resource = Resources.Load<GameObject>("Passenger-" + kind);
            if (resource != null) return resource;
            string fallback = RivalArtFallback(kind);
            return fallback != kind ? FindPassengerTemplate(fallback) : null;
        }

        void EnsureDimensionLineup()
        {
            if (dimensionLineupStage != null) return;
            // Uses the same preview layer with its own local lighting.
            EnsureEncounterPreview();
            var stageObject = new GameObject("Dimension hazard lineup") { hideFlags = HideFlags.HideAndDontSave };
            dimensionLineupStage = stageObject.transform;
            dimensionLineupStage.position = new Vector3(-10000f - Seat * 100f, -10000f, 10000f);
            for (int i = 0; i < LineupSlots; i++)
            {
                var slot = new GameObject("Lineup slot " + i) { hideFlags = HideFlags.HideAndDontSave };
                slot.transform.SetParent(dimensionLineupStage, false);
                slot.transform.localPosition = new Vector3((i - 1) * LineupSlotWidth, 0f, 0f);
                dimensionLineupSlots[i] = slot.transform;
            }

            dimensionLineupTexture = new RenderTexture(480 * LineupSlots, 270, 24, RenderTextureFormat.ARGB32)
            {
                name = "Dimension hazard lineup",
                antiAliasing = 2,
                hideFlags = HideFlags.HideAndDontSave
            };
            dimensionLineupTexture.Create();

            var cameraObject = new GameObject("Dimension lineup camera") { hideFlags = HideFlags.HideAndDontSave };
            cameraObject.transform.SetParent(dimensionLineupStage, false);
            cameraObject.transform.localPosition = new Vector3(0f, 0f, -12f);
            dimensionLineupCamera = cameraObject.AddComponent<Camera>();
            dimensionLineupCamera.clearFlags = CameraClearFlags.SolidColor;
            dimensionLineupCamera.backgroundColor = Color.clear;
            dimensionLineupCamera.cullingMask = 1 << EncounterPreviewLayer;
            dimensionLineupCamera.orthographic = true;
            dimensionLineupCamera.orthographicSize = LineupSlotHeight * .5f;
            dimensionLineupCamera.aspect = LineupSlots * 16f / 9f;
            dimensionLineupCamera.nearClipPlane = .1f;
            dimensionLineupCamera.farClipPlane = 30f;
            dimensionLineupCamera.allowHDR = false;
            dimensionLineupCamera.targetTexture = dimensionLineupTexture;
            dimensionLineupCamera.enabled = false;
            MenuPresentation.LightPreview(dimensionLineupStage, Vector3.zero, EncounterPreviewLayer);
        }

        void ClearDimensionLineup()
        {
            for (int i = 0; i < LineupSlots; i++)
            {
                dimensionHazardModels[i] = dimensionDemoSubjects[i] = null;
                dimensionRustGauges[i] = null;
                if (dimensionLineupSlots[i] == null) continue;
                foreach (Transform model in dimensionLineupSlots[i])
                {
                    model.gameObject.SetActive(false);
                    Destroy(model.gameObject);
                }
            }
            dimensionHazards = null;
            if (dimensionLineupCamera != null) dimensionLineupCamera.enabled = false;
        }

        void ReleaseDimensionLineup()
        {
            ClearDimensionLineup();
            if (dimensionLineupTexture != null)
            {
                if (dimensionLineupCamera != null) dimensionLineupCamera.targetTexture = null;
                dimensionLineupTexture.Release();
                Destroy(dimensionLineupTexture);
            }
            if (dimensionLineupStage != null) Destroy(dimensionLineupStage.gameObject);
            dimensionLineupStage = null;
            dimensionLineupCamera = null;
            dimensionLineupTexture = null;
        }

        void DrawDimensionHazard(Rect area, int slot, float alpha, float elapsed)
        {
            if (dimensionLineupTexture == null || dimensionDemoSubjects[slot] == null) return;
            float cycle = Mathf.Repeat(elapsed / 3.15f, 1f);
            float fade = Mathf.Min(PreviewEase(cycle, 0f, .065f), 1f - PreviewEase(cycle, .93f, 1f));
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha * fade);
            MenuPresentation.DrawTextureUV(area, dimensionLineupTexture,
                new Rect((float)slot / LineupSlots, 0f, 1f / LineupSlots, 1f));
            GUI.color = old;
        }

        public void DrawDimensionRevealOverlay(Rect view, float elapsed)
        {
            if (preRoundRevealStep == PreRoundRevealStep.RoundUnlocks)
            {
                DrawRoundUnlockOverlay(view, elapsed);
                return;
            }

            MenuPresentation.Backdrop(view);
            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / DimensionRevealConfirmDelay));
            if (alpha <= .001f) return;

            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            GUI.matrix = previousMatrix * MenuPresentation.Fit(view, 1200f, 640f);
            GUI.color = previousColor * new Color(1f, 1f, 1f, alpha);

            WorldBand world = DimensionWorld(dimensionRevealIndex);
            Color accent = DimensionIntroAccent(world);
            Color accentEdge = Color.Lerp(accent, MenuPresentation.Ink, .48f);
            Color recess = Color.Lerp(MenuPresentation.Wall, accent, .22f);
            Color paper = MenuPresentation.Paper;
            Color ink = MenuPresentation.Ink;
            Rect postcard = new Rect(42f, 44f, 430f, 510f);
            MenuPresentation.Plaque(postcard, paper, accentEdge, 10f);
            MenuPresentation.Fasteners(postcard, accentEdge);

            Rect badge = new Rect(postcard.center.x - 92f, 64f, 184f, 42f);
            MenuPresentation.Plaque(badge, accent, accentEdge, 4f);
            var heading = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19, alignment = TextAnchor.MiddleCenter, wordWrap = false
            };
            GameTypography.Apply(heading, true);
            heading.normal.textColor = MenuPresentation.DisplayColor(ink);
            var progress = GameManager.Instance;
            GUI.Label(badge, "ROUND " + (progress != null ? progress.RoundNumber : 1), heading);

            Rect picture = new Rect(62f, 126f, 390f, 278f);
            MenuPresentation.Plaque(picture, recess, accentEdge, 5f);
            if (DimensionRevealTexture != null)
                MenuPresentation.DrawTexture(new Rect(66f, 130f, 382f, 270f), DimensionRevealTexture, ScaleMode.ScaleToFit);

            heading.fontSize = 34;
            GUI.Label(new Rect(60f, 426f, 394f, 63f), DimensionIntroTitle(world), heading);
            var description = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19, alignment = TextAnchor.UpperCenter, wordWrap = true
            };
            GameTypography.Apply(description);
            description.normal.textColor = MenuPresentation.DisplayColor(ink);
            GUI.Label(new Rect(64f, 499f, 386f, 36f), "DRIVE THROUGH A GATE TO WARP", description);
            heading.fontSize = 26;
            heading.alignment = TextAnchor.MiddleLeft;
            description.fontSize = 20;
            description.alignment = TextAnchor.UpperLeft;
            int hazardCount = dimensionHazards?.Length ?? 0;
            float ticketHeight = hazardCount == 1 ? 274f : hazardCount == 2 ? 242f : 158f;
            float ticketsTop = hazardCount == 1 ? postcard.center.y - ticketHeight * .5f : postcard.y;
            for (int i = 0; i < hazardCount; i++)
            {
                Rect ticket = new Rect(496f, ticketsTop + i * (ticketHeight + 16f), 662f, ticketHeight);
                MenuPresentation.Card(ticket, accent, false, 8f);

                float previewWidth = hazardCount < 3 ? 317f : 233f;
                float previewHeight = previewWidth * 9f / 16f;
                Rect preview = new Rect(ticket.x + 20f, ticket.center.y - previewHeight * .5f,
                    previewWidth, previewHeight);
                MenuPresentation.Plaque(preview, recess, accentEdge, 3f);
                DrawDimensionHazard(preview, i, alpha, elapsed);
                float copyX = preview.xMax + 24f;
                float copyWidth = ticket.xMax - copyX - 20f;
                GUI.Label(new Rect(copyX, ticket.center.y - 47f, copyWidth, 42f),
                    dimensionHazards[i].Name, heading);
                GUI.Label(new Rect(copyX, ticket.center.y + 3f, copyWidth, 61f),
                    dimensionHazards[i].Caption, description);
            }

            if (elapsed >= DimensionRevealConfirmDelay)
            {
                Rect confirm = new Rect(450f, 572f, 300f, 50f);
                Color face = confirm.Contains(Event.current.mousePosition) ? paper : MenuPresentation.Teal;
                MenuPresentation.Plaque(confirm, face, ink, 5f);
                heading.alignment = TextAnchor.MiddleCenter;
                heading.fontSize = 19;
                GUI.Label(confirm, "CONTINUE", heading);
                DrawGameplayKeyHint(new Rect(confirm.xMax + 12f, confirm.y, 50f, 50f), GameplayConfirmKey);
                if (GUI.Button(confirm, GUIContent.none, GUIStyle.none))
                    dimensionRevealConfirmClicked = true;
            }

            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
        }

        public void DrawRoundUnlockOverlay(Rect view, float elapsed)
        {
            int roundNumber = GameManager.Instance != null ? GameManager.Instance.RoundNumber : 1;
            if (roundNumber <= 1) return;

            MenuPresentation.Backdrop(view);
            float alpha = Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01(elapsed / DimensionRevealConfirmDelay));
            if (alpha <= .001f) return;

            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            GUI.matrix = previousMatrix * MenuPresentation.Fit(view, 1200f, 640f);
            GUI.color = previousColor * new Color(1f, 1f, 1f, alpha);

            int dimension = GameManager.Instance != null ? GameManager.Instance.ActiveDimension : 0;
            Color accent = DimensionIntroAccent(DimensionWorld(dimension));
            Color edge = Color.Lerp(accent, MenuPresentation.Ink, .48f);
            Color paper = MenuPresentation.Paper;
            Color ink = MenuPresentation.Ink;
            // A centred round card (title-button style) and a plain subtitle.
            Rect roundCard = new Rect(470f, 22f, 260f, 66f);
            MenuPresentation.Card(roundCard, accent);

            var badgeText = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30, alignment = TextAnchor.MiddleCenter, wordWrap = false
            };
            GameTypography.Apply(badgeText, true);
            badgeText.normal.textColor = MenuPresentation.DisplayColor(ink);
            GUI.Label(roundCard, "ROUND " + roundNumber, badgeText);

            var heading = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = false
            };
            GameTypography.Apply(heading, true);
            heading.normal.textColor = MenuPresentation.DisplayColor(paper);
            GUI.Label(new Rect(70f, 96f, 1060f, 30f), "WHAT'S NEW THIS ROUND?", heading);

            int cardCount = roundNumber >= 3 ? 2 : 1;
            float cardHeight = cardCount == 2 ? 174f : 264f;
            float gap = 10f;
            float totalHeight = cardCount * cardHeight + (cardCount - 1) * gap;
            float cardTop = 132f + (416f - totalHeight) * .5f;
            for (int i = 0; i < cardCount; i++)
            {
                Rect card = new Rect(90f, cardTop + i * (cardHeight + gap), 1020f, cardHeight);
                if (roundNumber >= 3)
                {
                    if (i == 0) DrawRoundUnlockCard(card, accent, edge,
                        "!", "MONSTERS", "Monsters patrol the shaft and knock your elevator back. Go around them.",
                        UnlockDemo.Monster, elapsed);
                    else DrawRoundUnlockCard(card, accent, edge,
                        "↯", "TORNADOES + WORLD HAZARDS", "Tornadoes sweep across and spin you out; each world adds its own hazard.",
                        UnlockDemo.Tornado, elapsed);
                }
                else if (roundNumber == 2)
                {
                    DrawRoundUnlockCard(card, accent, edge,
                        "VIP", "VIP PASSENGERS", "Halfway through, one waiting passenger becomes a VIP worth +250. Only the first car to reach them gets the bonus. Race for it!",
                        UnlockDemo.Vip, elapsed);
                }
            }

            if (elapsed >= DimensionRevealConfirmDelay)
            {
                Rect confirm = new Rect(450f, 574f, 300f, 50f);
                MenuPresentation.Card(confirm, MenuPresentation.Teal, confirm.Contains(Event.current.mousePosition), 5f);
                badgeText.fontSize = 19;
                GUI.Label(confirm, "START ROUND", badgeText);
                DrawGameplayKeyHint(new Rect(confirm.xMax + 12f, confirm.y, 50f, 50f), GameplayConfirmKey);
                if (GUI.Button(confirm, GUIContent.none, GUIStyle.none))
                    dimensionRevealConfirmClicked = true;
            }

            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
        }

        enum UnlockDemo { Vip, Monster, Tornado }

        // A round-unlock card: a looping animated preview on the left (drawn with
        // the tutorial story's cartoon pieces) and the rule on the right.
        static void DrawRoundUnlockCard(Rect card, Color accent, Color edge,
            string mark, string title, string description, UnlockDemo demo, float elapsed)
        {
            MenuPresentation.Card(card, accent);
            float previewHeight = card.height - 34f;
            Rect icon = new Rect(card.x + 20f, card.y + 15f, previewHeight * 1.65f, previewHeight);
            MenuPresentation.Plaque(icon, edge, MenuPresentation.Ink, 4f);
            Rect stage = new Rect(icon.x + 5f, icon.y + 5f, icon.width - 10f, icon.height - 10f);
            DrawUnlockDemo(stage, demo, elapsed);

            var titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 26, alignment = TextAnchor.MiddleLeft, wordWrap = false
            };
            GameTypography.Apply(titleStyle, true);
            titleStyle.normal.textColor = MenuPresentation.DisplayColor(MenuPresentation.Ink);
            float textX = icon.xMax + 26f, textWidth = card.xMax - textX - 26f;
            GUI.Label(new Rect(textX, card.y + 18f, textWidth, 38f), title, titleStyle);

            var bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 19, alignment = TextAnchor.UpperLeft, wordWrap = true
            };
            GameTypography.Apply(bodyStyle);
            bodyStyle.normal.textColor = MenuPresentation.DisplayColor(MenuPresentation.Ink);
            GUI.Label(new Rect(textX, card.y + 60f, textWidth, card.height - 70f), description, bodyStyle);
        }

        // ---------- Animated unlock previews (loop every 4.2 s) ----------
        static readonly Color DemoWall = new Color32(226, 214, 236, 255);
        static readonly Color DemoFloor = new Color32(150, 112, 92, 255);
        static readonly Color DemoShaft = new Color32(92, 84, 110, 255);
        static readonly Color DemoCoral = new Color32(255, 124, 104, 255);
        static readonly Color DemoTeal = new Color32(75, 226, 202, 255);
        static readonly Color DemoGold = new Color32(255, 205, 82, 255);
        static readonly Color DemoInk = new Color32(29, 35, 49, 255);

        static void DrawUnlockDemo(Rect s, UnlockDemo demo, float elapsed)
        {
            float t = Mathf.Repeat(elapsed, 4.2f);
            float u = s.height / 220f;
            MenuManager.StoryFill(s, DemoWall);
            float floorY = s.yMax - s.height * .16f;
            MenuManager.StoryFill(new Rect(s.x, floorY, s.width, s.yMax - floorY), DemoFloor);
            switch (demo)
            {
                case UnlockDemo.Vip: DrawVipDemo(s, t, u, floorY); break;
                case UnlockDemo.Monster: DrawMonsterDemo(s, t, u, floorY); break;
                case UnlockDemo.Tornado: DrawTornadoDemo(s, t, u, floorY); break;
            }
        }

        static float DemoEase(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        // A crowned VIP glows at the landing; both lifts race down; coral wins, +250.
        static void DrawVipDemo(Rect s, float t, float u, float floorY)
        {
            float laneA = s.x + s.width * .2f, laneB = s.x + s.width * .4f;
            MenuManager.StoryFill(new Rect(laneA - 24f * u, s.y, 48f * u, floorY - s.y), DemoShaft);
            MenuManager.StoryFill(new Rect(laneB - 24f * u, s.y, 48f * u, floorY - s.y), DemoShaft);
            Vector2 carSize = new Vector2(42f, 56f) * u;
            float coralDrop = DemoEase((t - .2f) / 1.1f), tealDrop = DemoEase((t - .2f) / 1.9f);
            Rect coral = new Rect(laneA - carSize.x * .5f, Mathf.Lerp(s.y + 4f, floorY - carSize.y, coralDrop), carSize.x, carSize.y);
            Rect teal = new Rect(laneB - carSize.x * .5f, Mathf.Lerp(s.y + 4f, floorY - carSize.y, tealDrop), carSize.x, carSize.y);
            MenuManager.DrawStoryCar(coral, DemoCoral, DemoEase((t - 1.3f) / .2f), 0f);
            MenuManager.DrawStoryCar(teal, DemoTeal, 0f, 0f);

            // The VIP: glowing, crowned, hopping into the coral car.
            float hop = DemoEase((t - 1.55f) / .5f);
            Vector2 home = new Vector2(s.x + s.width * .78f, floorY);
            Vector2 feet = Vector2.Lerp(home, new Vector2(coral.center.x, floorY - 4f * u), hop)
                + Vector2.down * Mathf.Sin(hop * Mathf.PI) * 40f * u;
            if (hop < .96f)
            {
                float glow = (34f + 6f * Mathf.Sin(t * 6f)) * u;
                MenuManager.StoryRound(new Rect(feet.x - glow, feet.y - glow * 1.9f, glow * 2f, glow * 2f),
                    new Color(DemoGold.r, DemoGold.g, DemoGold.b, .3f), glow);
                float height = 62f * u * (1f - hop * .5f);
                MenuManager.DrawStoryBean(feet, height, new Color32(255, 222, 130, 255), false, t);
                float crownY = feet.y - height - 12f * u;
                MenuManager.StoryFill(new Rect(feet.x - 14f * u, crownY + 6f * u, 28f * u, 8f * u), DemoGold);
                for (int i = 0; i < 3; i++)
                    MenuManager.StoryFill(new Rect(feet.x - 14f * u + i * 10f * u, crownY + (i == 1 ? -2f : 1f) * u, 8f * u, 9f * u), DemoGold);
            }
            // +250 floats up from the winning car.
            float bonus = Mathf.Clamp01((t - 2.05f) / 1.2f);
            if (bonus > 0f && bonus < 1f)
            {
                var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(1, Mathf.RoundToInt(26f * u)), alignment = TextAnchor.MiddleCenter };
                GameTypography.Apply(style, true);
                Rect label = new Rect(coral.center.x - 50f * u, coral.y - 34f * u - bonus * 30f * u, 100f * u, 30f * u);
                MenuPresentation.Label(label, new GUIContent("+250"), style, new Color(DemoGold.r, DemoGold.g, DemoGold.b, 1f - bonus * bonus));
            }
            // Teal arrives too late and fumes.
            if (t > 2.4f)
                for (int i = 0; i < 2; i++)
                {
                    float rise = Mathf.Repeat(t * 1.5f + i * .5f, 1f);
                    MenuManager.StoryRound(new Rect(teal.center.x - 12f * u + i * 14f * u, teal.y - 8f * u - rise * 26f * u, 12f * u, 12f * u),
                        new Color(1f, 1f, 1f, .8f * (1f - rise)), 6f * u);
                }
        }

        // A monster bobs in the shaft; the lift bonks into it, bounces, changes lane and passes.
        static void DrawMonsterDemo(Rect s, float t, float u, float floorY)
        {
            float laneA = s.x + s.width * .36f, laneB = s.x + s.width * .62f;
            MenuManager.StoryFill(new Rect(laneA - 24f * u, s.y, 48f * u, floorY - s.y), DemoShaft);
            MenuManager.StoryFill(new Rect(laneB - 24f * u, s.y, 48f * u, floorY - s.y), DemoShaft);
            Vector2 monster = new Vector2(laneA, s.y + s.height * .3f + Mathf.Sin(t * 3f) * 6f * u);
            float size = 50f * u;
            MenuManager.StoryRound(new Rect(monster.x - size * .5f - 3f, monster.y - size * .5f - 3f, size + 6f, size + 6f), DemoInk, size * .5f);
            MenuManager.StoryRound(new Rect(monster.x - size * .5f, monster.y - size * .5f, size, size), new Color32(150, 92, 220, 255), size * .5f);
            for (int side = -1; side <= 1; side += 2)
            {
                MenuManager.StoryRound(new Rect(monster.x + side * 10f * u - 6f * u, monster.y - 10f * u, 12f * u, 12f * u), Color.white, 6f * u);
                MenuManager.StoryRound(new Rect(monster.x + side * 10f * u - 3f * u, monster.y - 6f * u, 6f * u, 6f * u), DemoInk, 3f * u);
                MenuManager.StoryFill(new Rect(monster.x + side * 16f * u - 4f * u, monster.y - size * .5f - 8f * u, 8f * u, 12f * u), new Color32(150, 92, 220, 255));
            }
            Vector2 carSize = new Vector2(40f, 54f) * u;
            float bottomY = floorY - carSize.y;
            float hitY = monster.y + size * .5f + 2f;
            // 0-1.2 climb to the monster, 1.2-1.9 bounce back, 2.2-2.7 change lane, 2.7-4 climb past.
            float x = laneA, y;
            if (t < 1.2f) y = Mathf.Lerp(bottomY, hitY, DemoEase(t / 1.2f));
            else if (t < 1.9f) y = hitY + Mathf.Sin(DemoEase((t - 1.2f) / .7f) * Mathf.PI * .5f) * 60f * u;
            else
            {
                y = hitY + 60f * u;
                x = Mathf.Lerp(laneA, laneB, DemoEase((t - 2.2f) / .5f));
                y = Mathf.Lerp(y, s.y + 6f, DemoEase((t - 2.7f) / 1.2f));
            }
            Rect car = new Rect(x - carSize.x * .5f, y, carSize.x, carSize.y);
            float wobble = t > 1.2f && t < 1.9f ? Mathf.Sin((t - 1.2f) * 30f) * 8f * (1.9f - t) : 0f;
            MenuManager.DrawStoryCar(car, DemoCoral, 0f, wobble);
            if (t > 1.15f && t < 1.6f)
            {
                float burst = (t - 1.15f) / .45f;
                Vector2 at = new Vector2(laneA, hitY);
                for (int i = 0; i < 6; i++)
                {
                    float angle = i * Mathf.PI / 3f;
                    Vector2 p = at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (8f + 34f * burst) * u;
                    MenuManager.StoryRound(new Rect(p.x - 5f * u, p.y - 5f * u, 10f * u, 10f * u),
                        new Color(DemoGold.r, DemoGold.g, DemoGold.b, 1f - burst), 5f * u);
                }
            }
        }

        // A tornado sweeps across the landing and sends the lift spinning.
        static void DrawTornadoDemo(Rect s, float t, float u, float floorY)
        {
            Vector2 carSize = new Vector2(44f, 58f) * u;
            float carX = s.x + s.width * .55f;
            float sweep = Mathf.Lerp(s.x + 30f * u, s.xMax - 30f * u, Mathf.Clamp01(t / 3f));
            // Stacked, wobbling rings make the funnel.
            for (int ring = 0; ring < 7; ring++)
            {
                float width = (16f + ring * 9f) * u;
                float y = floorY - 10f * u - ring * 15f * u;
                float wob = Mathf.Sin(t * 9f + ring * .8f) * 6f * u;
                MenuManager.StoryRound(new Rect(sweep + wob - width * .5f, y - 6f * u, width, 12f * u),
                    new Color(.55f, .62f, .74f, .85f), 6f * u);
            }
            for (int i = 0; i < 5; i++)
            {
                float angle = t * 7f + i * 1.3f;
                Vector2 bit = new Vector2(sweep + Mathf.Cos(angle) * 34f * u, floorY - 30f * u - i * 16f * u);
                MenuManager.StoryRound(new Rect(bit.x - 3f * u, bit.y - 3f * u, 6f * u, 6f * u), new Color32(120, 110, 140, 255), 3f * u);
            }
            // The lift spins while the funnel passes over it.
            float hit = Mathf.Clamp01((sweep - (carX - 30f * u)) / (60f * u));
            float spin = hit > 0f && hit < 1f ? hit * 720f : 0f;
            float slide = hit >= 1f ? 16f * u : hit * 16f * u;
            Rect car = new Rect(carX - carSize.x * .5f + slide, floorY - carSize.y, carSize.x, carSize.y);
            MenuManager.StoryTransform(car.center, spin, Vector2.one, () => MenuManager.DrawStoryCar(car, DemoTeal, 0f, 0f));
            if (hit > 0f && hit < 1f)
                for (int i = 0; i < 3; i++)
                {
                    float angle = t * 10f + i * 2.1f;
                    Vector2 star = car.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * .5f) * 34f * u + Vector2.down * 36f * u;
                    MenuManager.StoryRound(new Rect(star.x - 4f * u, star.y - 4f * u, 8f * u, 8f * u), DemoGold, 4f * u);
                }
        }
    }
}
