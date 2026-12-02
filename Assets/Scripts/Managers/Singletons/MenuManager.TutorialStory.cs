using System;
using UnityEngine;
using UnityEngine.InputSystem;
using CrazyElevator.Shared;

namespace CrazyElevator.Managers
{
    // The tutorial's story, told as short animated storybook scenes drawn with
    // IMGUI shapes (no extra art needed). The prologue plays before the practice
    // shift; the epilogue replaces the old closing text lines.
    //   Prologue: Multiverse Transit tower -> the Boss offers one promotion ->
    //             passengers can't wait -> beat your colleague to every rider
    //   Epilogue: deliver and keep the Boss happy -> best of 3 is promoted, the other is fired
    // Any player's confirm (or Space / Enter / click) skips to the next scene.
    public sealed partial class MenuManager
    {
        enum StoryScene { Tower, Promotion, Waiting, Rivals, Deliver, Win }

        // The promotion story: two operators at Multiverse Transit, one promotion.
        static readonly StoryScene[] PrologueScenes =
            { StoryScene.Tower, StoryScene.Promotion, StoryScene.Waiting, StoryScene.Rivals };
        static readonly StoryScene[] EpilogueScenes = { StoryScene.Deliver, StoryScene.Win };
        const float StorySceneSeconds = 3.9f;
        const float StoryFadeSeconds = .28f;

        StoryScene[] storyScenes = Array.Empty<StoryScene>();
        int storySceneIndex;
        float storyTime;
        bool tutorialPrologueActive;

        static readonly Color StoryInk = new Color32(29, 35, 49, 255);
        static readonly Color StoryCream = new Color32(250, 244, 230, 255);
        static readonly Color StoryCoral = new Color32(255, 124, 104, 255);
        static readonly Color StoryTeal = new Color32(75, 226, 202, 255);
        static readonly Color StoryGold = new Color32(255, 205, 82, 255);
        static readonly Color[] StoryWorlds =
        {
            new Color32(130, 165, 214, 255), new Color32(236, 118, 188, 255), new Color32(48, 196, 210, 255),
            new Color32(145, 204, 144, 255), new Color32(174, 143, 242, 255)
        };
        static readonly Color[] StoryBeans =
        {
            new Color32(255, 180, 120, 255), new Color32(140, 200, 255, 255), new Color32(190, 150, 255, 255),
            new Color32(255, 150, 190, 255)
        };

        void BeginTutorialStory(StoryScene[] scenes)
        {
            storyScenes = scenes ?? Array.Empty<StoryScene>();
            storySceneIndex = 0;
            storyTime = 0f;
            if (storyScenes.Length > 0) SfxManager.Instance?.PlayGuideStep();
        }

        // Returns true once the last scene has finished.
        bool UpdateTutorialStory()
        {
            if (storySceneIndex >= storyScenes.Length) return true;
            float before = storyTime;
            storyTime += CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime;
            PlayStoryCues(storyScenes[storySceneIndex], before, storyTime);
            if (storyTime >= StorySceneSeconds || StorySkipPressed())
            {
                storySceneIndex++;
                storyTime = 0f;
                if (storySceneIndex >= storyScenes.Length) return true;
                SfxManager.Instance?.PlayGuideStep();
            }
            return false;
        }

        bool StorySkipPressed()
        {
            if (storyTime < .45f) return false;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
                return true;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
            InputManager input = InputManager.Instance;
            if (input == null) return false;
            for (int seat = 0; seat < 2; seat++)
                if (input.ReadForSeat(seat, true).ConfirmPressed) return true;
            return false;
        }

        static bool Crossed(float before, float after, float at) => before < at && after >= at;

        // Sound effects timed to each scene's animation.
        static void PlayStoryCues(StoryScene scene, float before, float after)
        {
            SfxManager sfx = SfxManager.Instance;
            if (sfx == null) return;
            switch (scene)
            {
                case StoryScene.Tower:
                    for (int i = 0; i < 5; i++)
                        if (Crossed(before, after, .7f + i * .22f)) sfx.PlayComboCoin(i + 1, .32f);
                    break;
                case StoryScene.Promotion:
                    if (Crossed(before, after, .55f)) sfx.PlayWorldSelected();
                    if (Crossed(before, after, 2.1f)) sfx.PlayBoing(.45f);
                    break;
                case StoryScene.Waiting:
                    if (Crossed(before, after, 2.25f)) sfx.PlayBoing(.5f);
                    if (Crossed(before, after, 2.5f)) sfx.PlayWorldSelected();
                    for (int i = 0; i < 3; i++)
                        if (Crossed(before, after, 2.75f + i * .25f)) sfx.PlayPop(.5f);
                    break;
                case StoryScene.Rivals:
                    if (Crossed(before, after, 1.7f)) { sfx.PlayCrashLayer(); sfx.PlayBoing(.6f); }
                    if (Crossed(before, after, 2.95f)) sfx.PlayPop(.55f);
                    break;
                case StoryScene.Deliver:
                    if (Crossed(before, after, .95f)) sfx.PlayWorldSelected();
                    if (Crossed(before, after, 1.25f)) sfx.PlayPop(.5f);
                    for (int i = 0; i < 3; i++)
                        if (Crossed(before, after, 2.05f + i * .22f)) sfx.PlayComboCoin(i + 1, .55f);
                    break;
                case StoryScene.Win:
                    if (Crossed(before, after, 2.15f)) sfx.PlayWorldSelected();
                    if (Crossed(before, after, 2.3f)) sfx.PlayComboCoin(6, .6f);
                    if (Crossed(before, after, 2.7f)) sfx.PlayBoing(.5f);
                    break;
            }
        }

        // ---------- Drawing ----------
        void DrawTutorialStory(Rect view)
        {
            if (Event.current.type != EventType.Repaint || storySceneIndex >= storyScenes.Length) return;
            StoryScene scene = storyScenes[storySceneIndex];
            float t = storyTime;
            MenuPresentation.Backdrop(view);
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColour = GUI.color;
            GUI.matrix = previousMatrix * MenuPresentation.Fit(view, 1200f, 640f);
            try
            {
                // A storybook frame; the picture fades between scenes.
                Rect frame = new Rect(150f, 46f, 900f, 470f);
                Color brassEdge = new Color32(130, 82, 48, 255);
                MenuPresentation.Plaque(new Rect(frame.x - 14f, frame.y - 14f, frame.width + 28f, frame.height + 28f),
                    MenuPresentation.Brass, brassEdge, 10f);
                MenuPresentation.Fasteners(new Rect(frame.x - 14f, frame.y - 14f, frame.width + 28f, frame.height + 28f), brassEdge);
                float fade = Mathf.Min(Mathf.Clamp01(t / StoryFadeSeconds),
                    Mathf.Clamp01((StorySceneSeconds - t) / StoryFadeSeconds));
                StoryFill(frame, StorySky(scene));
                GUI.color = new Color(1f, 1f, 1f, fade);
                switch (scene)
                {
                    case StoryScene.Tower: DrawStoryTower(frame, t); break;
                    case StoryScene.Promotion: DrawStoryPromotion(frame, t); break;
                    case StoryScene.Waiting: DrawStoryWaiting(frame, t); break;
                    case StoryScene.Rivals: DrawStoryRivals(frame, t); break;
                    case StoryScene.Deliver: DrawStoryDeliver(frame, t); break;
                    case StoryScene.Win: DrawStoryWin(frame, t); break;
                }
                GUI.color = previousColour;

                // One short storybook line per scene; the picture tells the rest.
                var captionStyle = new GUIStyle(cardTitle) { fontSize = 32, alignment = TextAnchor.MiddleCenter, wordWrap = false };
                float rise = (1f - EaseOutBack01(Mathf.Clamp01((t - .15f) / .4f))) * 18f;
                Color captionColour = StoryCream;
                captionColour.a = fade;
                MenuPresentation.Label(new Rect(150f, 540f + rise, 900f, 46f), new GUIContent(StoryCaption(scene)),
                    captionStyle, captionColour);

                // Scene dots and a skip hint.
                for (int i = 0; i < storyScenes.Length; i++)
                {
                    float size = i == storySceneIndex ? 14f : 9f;
                    float x = 600f + (i - (storyScenes.Length - 1) * .5f) * 24f - size * .5f;
                    StoryRound(new Rect(x, 598f - size * .5f, size, size),
                        i <= storySceneIndex ? StoryGold : new Color(1f, 1f, 1f, .25f), size * .5f);
                }
                var hint = new GUIStyle(caption) { fontSize = 15, alignment = TextAnchor.MiddleRight };
                MenuPresentation.Label(new Rect(800f, 586f, 250f, 26f),
                    new GUIContent((KeyboardHintsEnabled ? "SPACE / C" : "A") + "  NEXT  ›"), hint,
                    new Color(1f, 1f, 1f, .6f));
                // The bar under the frame fills as the scene plays.
                StoryFill(new Rect(frame.x, frame.yMax + 4f, frame.width * Mathf.Clamp01(t / StorySceneSeconds), 4f), StoryGold);
            }
            finally
            {
                GUI.matrix = previousMatrix;
                GUI.color = previousColour;
            }
        }

        static string StoryCaption(StoryScene scene)
        {
            switch (scene)
            {
                case StoryScene.Tower: return "MULTIVERSE TRANSIT: ONE TOWER, FIVE WORLDS.";
                case StoryScene.Promotion: return "TWO OPERATORS. ONE PROMOTION.";
                case StoryScene.Waiting: return "PASSENGERS HATE WAITING.";
                case StoryScene.Rivals: return "BEAT YOUR COLLEAGUE TO EVERY RIDER!";
                case StoryScene.Deliver: return "DELIVER RIDERS. KEEP THE BOSS HAPPY.";
                default: return "BEST OF 3 GETS PROMOTED. THE OTHER IS FIRED!";
            }
        }

        static Color StorySky(StoryScene scene)
        {
            switch (scene)
            {
                case StoryScene.Tower: return new Color32(42, 48, 86, 255);
                case StoryScene.Promotion: return new Color32(226, 220, 236, 255);
                case StoryScene.Waiting: return new Color32(232, 214, 186, 255);
                case StoryScene.Rivals: return new Color32(60, 70, 108, 255);
                case StoryScene.Deliver: return new Color32(214, 232, 220, 255);
                default: return new Color32(44, 30, 52, 255);
            }
        }

        // Scene 1: a tower whose floors light up as five worlds; a lift zips through them.
        void DrawStoryTower(Rect frame, float t)
        {
            float ground = frame.yMax - 40f;
            // Stars twinkle in the night sky.
            for (int i = 0; i < 26; i++)
            {
                float x = frame.x + 20f + StoryHash(i) * (frame.width - 40f);
                float y = frame.y + 16f + StoryHash(i + 40) * 200f;
                float twinkle = .4f + .6f * Mathf.Abs(Mathf.Sin(t * 2.4f + i));
                StoryRound(new Rect(x, y, 4f, 4f), new Color(1f, 1f, 1f, twinkle * .8f), 2f);
            }
            StoryFill(new Rect(frame.x, ground, frame.width, frame.yMax - ground), new Color32(58, 72, 70, 255));

            float rise = EaseOutBack01(Mathf.Clamp01(t / .9f));
            const float floorHeight = 64f;
            float towerHeight = floorHeight * 5f * rise;
            Rect tower = new Rect(frame.center.x - 150f, ground - towerHeight, 300f, towerHeight);
            StoryRound(new Rect(tower.x - 8f, tower.y - 8f, tower.width + 16f, tower.height + 8f), StoryInk, 10f);
            for (int i = 0; i < 5; i++)
            {
                float lit = Mathf.Clamp01((t - .7f - i * .22f) / .25f);
                Rect floor = new Rect(tower.x, ground - floorHeight * (i + 1) * rise, tower.width, floorHeight * rise - 4f);
                if (floor.height <= 1f) continue;
                StoryFill(floor, Color.Lerp(new Color32(70, 74, 96, 255), StoryWorlds[i], lit));
                if (lit <= 0f) continue;
                DrawStoryWorldDetail(floor, i, t, lit);
            }
            // Roof with a little flag.
            if (rise > .95f)
            {
                Rect roof = new Rect(tower.x - 20f, tower.y - 30f, tower.width + 40f, 26f);
                StoryRound(roof, StoryCoral, 12f);
                StoryFill(new Rect(tower.center.x - 2f, roof.y - 46f, 4f, 46f), StoryCream);
                float wave = Mathf.Sin(t * 6f) * 4f;
                StoryFill(new Rect(tower.center.x + 2f, roof.y - 46f + wave * .2f, 34f, 20f + wave * .3f), StoryGold);
            }
            // The shaft and a lift bouncing between the worlds.
            Rect shaft = new Rect(tower.center.x - 22f, tower.y, 44f, tower.height);
            StoryFill(shaft, new Color(0f, 0f, 0f, .25f));
            if (t > 1.6f)
            {
                float travel = (Mathf.Sin((t - 1.6f) * 2.2f - Mathf.PI * .5f) * .5f + .5f) * 4f;
                Rect car = new Rect(shaft.x + 4f, ground - floorHeight * (travel + 1f) + 8f, 36f, 48f);
                DrawStoryCar(car, StoryCoral, .0f, 0f);
            }
        }

        void DrawStoryWorldDetail(Rect floor, int world, float t, float alpha)
        {
            Color detail = Color.Lerp(StoryWorlds[world], Color.white, .55f);
            detail.a = alpha;
            switch (world)
            {
                case 0: // Office windows
                    for (int i = 0; i < 4; i++)
                        if (i != 2) StoryFill(new Rect(floor.x + 22f + i * 70f, floor.y + 14f, 36f, floor.height - 28f), detail);
                    break;
                case 1: // Candy polka dots
                    for (int i = 0; i < 6; i++)
                        StoryRound(new Rect(floor.x + 16f + i * 48f, floor.y + 12f + (i % 2) * 18f, 18f, 18f), detail, 9f);
                    break;
                case 2: // Bubbles rising
                    for (int i = 0; i < 6; i++)
                    {
                        float y = Mathf.Repeat(t * 30f + i * 13f, floor.height - 12f);
                        StoryRound(new Rect(floor.x + 20f + i * 46f, floor.yMax - 14f - y, 10f, 10f), detail, 5f);
                    }
                    break;
                case 3: // Round trees
                    for (int i = 0; i < 4; i++)
                    {
                        if (i == 2) continue;
                        float x = floor.x + 30f + i * 72f;
                        StoryFill(new Rect(x + 12f, floor.yMax - 20f, 8f, 18f), new Color(.45f, .3f, .2f, alpha));
                        StoryRound(new Rect(x, floor.y + 8f, 32f, 32f), detail, 16f);
                    }
                    break;
                case 4: // Stars
                    for (int i = 0; i < 7; i++)
                    {
                        float s = 3f + 3f * Mathf.Abs(Mathf.Sin(t * 3f + i));
                        StoryRound(new Rect(floor.x + 18f + i * 40f, floor.y + 14f + (i % 3) * 12f, s, s), detail, s * .5f);
                    }
                    break;
            }
        }

        // Scene 2: the Boss raises a gold CHIEF badge; two operators hop with
        // excitement, then glare at each other.
        void DrawStoryPromotion(Rect frame, float t)
        {
            float floorY = frame.yMax - 70f;
            StoryFill(new Rect(frame.x, floorY, frame.width, frame.yMax - floorY), new Color32(150, 132, 170, 255));
            // Office window and a "MULTIVERSE TRANSIT" sign.
            Rect window = new Rect(frame.x + 60f, frame.y + 40f, 220f, 150f);
            StoryRound(window, StoryInk, 8f);
            StoryRound(new Rect(window.x + 8f, window.y + 8f, window.width - 16f, window.height - 16f), new Color32(120, 170, 230, 255), 4f);
            for (int i = 0; i < 4; i++)
                StoryRound(new Rect(window.x + 20f + i * 48f, window.yMax - 40f - (i % 2) * 30f, 30f, 32f + (i % 2) * 30f),
                    new Color32(80, 110, 170, 255), 3f);

            // The Boss: a big bean with a tie, centre stage.
            Vector2 bossFeet = new Vector2(frame.center.x, floorY);
            DrawStoryBean(bossFeet, 190f, new Color32(150, 140, 130, 255), false, t);
            StoryFill(new Rect(bossFeet.x - 8f, bossFeet.y - 100f, 16f, 52f), StoryCoral);
            StoryFill(new Rect(bossFeet.x - 22f, bossFeet.y - 196f, 44f, 10f), StoryInk);
            // The CHIEF badge rises above the Boss and sparkles.
            float rise = EaseOutBack01(Mathf.Clamp01((t - .25f) / .6f));
            Vector2 badge = new Vector2(bossFeet.x, Mathf.Lerp(bossFeet.y - 150f, frame.y + 70f, rise));
            if (t > .25f)
            {
                StoryRound(new Rect(badge.x - 54f, badge.y - 54f, 108f, 108f), StoryInk, 54f);
                StoryRound(new Rect(badge.x - 48f, badge.y - 48f, 96f, 96f), StoryGold, 48f);
                var badgeText = new GUIStyle(cardTitle) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
                MenuPresentation.Label(new Rect(badge.x - 48f, badge.y - 20f, 96f, 40f), new GUIContent("CHIEF"), badgeText,
                    StoryInk * GUI.color);
                for (int i = 0; i < 6; i++)
                {
                    float angle = t * 2f + i * Mathf.PI / 3f;
                    Vector2 spark = badge + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 78f;
                    float size = 8f + 5f * Mathf.Abs(Mathf.Sin(t * 5f + i));
                    StoryRound(new Rect(spark.x - size * .5f, spark.y - size * .5f, size, size), StoryGold, size * .5f);
                }
            }
            // Two operators in caps: excited hops, then a rivalry glare.
            for (int side = -1; side <= 1; side += 2)
            {
                bool glare = t > 2.1f;
                float hop = !glare ? Mathf.Abs(Mathf.Sin(t * 7f + side)) * 22f : 0f;
                Vector2 feet = new Vector2(bossFeet.x + side * 250f, floorY - hop);
                Color body = side < 0 ? StoryCoral : StoryTeal;
                DrawStoryBean(feet, 110f, Color.Lerp(body, StoryCream, .25f), glare, t + side);
                StoryFill(new Rect(feet.x - 34f, feet.y - 112f, 68f, 14f), body);
                StoryFill(new Rect(feet.x + side * -10f - 20f, feet.y - 104f, 40f, 6f), body);
                if (glare)
                {
                    // Little lightning between the two rivals.
                    float zap = Mathf.Repeat(t * 6f, 1f);
                    StoryFill(new Rect(bossFeet.x - 110f + zap * 30f, floorY - 70f, 26f, 6f), StoryGold);
                    StoryFill(new Rect(bossFeet.x + 84f - zap * 30f, floorY - 70f, 26f, 6f), StoryGold);
                }
            }
        }

        // Scene 3: a queue of impatient riders; a lift arrives and they hop in.
        void DrawStoryWaiting(Rect frame, float t)
        {
            float floorY = frame.yMax - 80f;
            StoryFill(new Rect(frame.x, floorY, frame.width, frame.yMax - floorY), new Color32(170, 128, 98, 255));
            StoryFill(new Rect(frame.x, floorY, frame.width, 6f), new Color32(120, 86, 66, 255));
            // A big clock ticks on the wall.
            Vector2 clock = new Vector2(frame.x + 150f, frame.y + 110f);
            StoryRound(new Rect(clock.x - 50f, clock.y - 50f, 100f, 100f), StoryInk, 50f);
            StoryRound(new Rect(clock.x - 43f, clock.y - 43f, 86f, 86f), StoryCream, 43f);
            StoryHand(clock, t * 360f, 34f, 4f, StoryInk);
            StoryHand(clock, t * 30f, 22f, 6f, StoryInk);

            // The shaft on the right, with the lift dropping in.
            Rect shaft = new Rect(frame.xMax - 210f, frame.y, 150f, floorY - frame.y);
            StoryFill(shaft, new Color32(90, 84, 104, 255));
            float arrive = EaseOutBounce01(Mathf.Clamp01((t - 1.75f) / .55f));
            Rect car = new Rect(shaft.x + 10f, Mathf.Lerp(frame.y - 200f, floorY - 170f, arrive), 130f, 170f);
            float doors = Mathf.Clamp01((t - 2.5f) / .25f);
            DrawStoryCar(car, StoryTeal, doors, 0f);

            for (int i = 0; i < 3; i++)
            {
                float hop = Mathf.Clamp01((t - 2.75f - i * .25f) / .35f);
                float startX = frame.x + 320f + i * 110f;
                float x = Mathf.Lerp(startX, car.center.x - 20f + i * 20f, hop);
                float jump = Mathf.Sin(hop * Mathf.PI) * 70f;
                float tap = hop > 0f ? 0f : Mathf.Abs(Mathf.Sin(t * 9f + i * 1.7f)) * 7f;
                float patience = Mathf.Clamp01(1f - t / (2.4f + i * .5f));
                bool angry = patience < .35f && hop <= 0f;
                float squeeze = hop > .9f ? 1f - (hop - .9f) * 5f : 1f;
                Vector2 feet = new Vector2(x, floorY - tap - jump);
                if (squeeze > .05f)
                    DrawStoryBean(feet, 96f * squeeze, StoryBeans[i], angry, t + i);
                if (hop <= 0f)
                {
                    // Patience bar above each rider drains from green to red.
                    Rect bar = new Rect(startX - 34f, floorY - 140f, 68f, 12f);
                    StoryRound(bar, new Color(0f, 0f, 0f, .35f), 6f);
                    StoryRound(new Rect(bar.x + 2f, bar.y + 2f, (bar.width - 4f) * patience, bar.height - 4f),
                        Color.Lerp(StoryCoral, new Color32(120, 210, 110, 255), patience), 4f);
                    if (angry)
                        for (int puff = 0; puff < 2; puff++)
                        {
                            float rise = Mathf.Repeat(t * 1.6f + puff * .5f, 1f);
                            StoryRound(new Rect(startX + (puff == 0 ? -26f : 18f), floorY - 110f - rise * 30f, 14f, 14f),
                                new Color(1f, 1f, 1f, .7f * (1f - rise)), 7f);
                        }
                }
            }
        }

        // Scene 3: two lifts race up side by side, bump, and one steals the rider.
        void DrawStoryRivals(Rect frame, float t)
        {
            // Floors stream downward to sell the climb.
            for (int i = 0; i < 6; i++)
            {
                float y = frame.y + Mathf.Repeat(i * 90f + t * 260f * (t < 2.5f ? 1f : .2f), frame.height);
                StoryFill(new Rect(frame.x, y, frame.width, 5f), new Color(1f, 1f, 1f, .12f));
            }
            float centre = frame.center.x;
            float swerve = t < 1.4f ? 0f : t < 1.7f ? Mathf.SmoothStep(0f, 1f, (t - 1.4f) / .3f) : 0f;
            float recoil = t >= 1.7f ? Mathf.Exp(-(t - 1.7f) * 3f) * Mathf.Sin((t - 1.7f) * 18f) : 0f;
            float apart = 110f - 60f * swerve + 70f * Mathf.Clamp01((t - 1.7f) * 4f) * (1f - Mathf.Clamp01((t - 2.2f) * 2f)) * .6f;
            float baseY = frame.y + 180f + Mathf.Sin(t * 10f) * 4f;
            // Coral pulls ahead after the bump and reaches the waiting rider first.
            float climb = Mathf.Clamp01((t - 2.4f) / .5f);
            Rect coral = new Rect(centre - apart - 60f + recoil * 10f, baseY - 90f * climb, 110f, 140f);
            Rect teal = new Rect(centre + apart - 50f - recoil * 10f, baseY + 40f * climb, 110f, 140f);
            float tealSpin = t >= 1.7f && t < 2.3f ? (t - 1.7f) / .6f * 360f : 0f;
            DrawStoryCar(coral, StoryCoral, climb > .95f ? 1f : 0f, -recoil * 8f);
            StoryTransform(teal.center, tealSpin, Vector2.one, () => DrawStoryCar(teal, StoryTeal, 0f, 0f));
            // Bump: a star of sparks between the cars.
            if (t >= 1.7f && t < 2.25f)
            {
                float burst = (t - 1.7f) / .55f;
                Vector2 at = new Vector2(centre, baseY + 60f);
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI / 4f;
                    Vector2 p = at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (20f + 70f * burst);
                    StoryRound(new Rect(p.x - 8f, p.y - 8f, 16f, 16f), new Color(StoryGold.r, StoryGold.g, StoryGold.b, 1f - burst), 8f);
                }
                StoryTransform(at, 45f * burst, Vector2.one * (1.4f - burst * .6f), () =>
                {
                    StoryFill(new Rect(at.x - 34f, at.y - 6f, 68f, 12f), StoryCream);
                    StoryFill(new Rect(at.x - 6f, at.y - 34f, 12f, 68f), StoryCream);
                });
            }
            // The waiting rider on a ledge above, who hops into the coral car.
            float hop = Mathf.Clamp01((t - 2.95f) / .4f);
            Vector2 ledge = new Vector2(coral.center.x - 150f, frame.y + 110f);
            StoryFill(new Rect(ledge.x - 60f, ledge.y, 120f, 10f), StoryCream);
            if (hop < .95f)
            {
                Vector2 feet = Vector2.Lerp(ledge, new Vector2(coral.center.x, coral.yMax - 20f), hop)
                    + Vector2.down * Mathf.Sin(hop * Mathf.PI) * 60f;
                DrawStoryBean(feet, 70f, StoryBeans[3], false, t);
            }
            // Teal fumes after losing the rider.
            if (t > 3.1f)
                for (int puff = 0; puff < 3; puff++)
                {
                    float rise = Mathf.Repeat(t * 1.4f + puff * .33f, 1f);
                    StoryRound(new Rect(teal.center.x - 30f + puff * 22f, teal.y - 10f - rise * 50f, 18f, 18f),
                        new Color(1f, 1f, 1f, .75f * (1f - rise)), 9f);
                }
        }

        // Scene 4: the lift arrives, the rider hops out, and coins fly into the score.
        void DrawStoryDeliver(Rect frame, float t)
        {
            float floorY = frame.yMax - 90f;
            StoryFill(new Rect(frame.x, floorY, frame.width, frame.yMax - floorY), new Color32(120, 170, 130, 255));
            Rect shaft = new Rect(frame.x + 90f, frame.y, 170f, floorY - frame.y);
            StoryFill(shaft, new Color32(90, 110, 104, 255));
            float arrive = EaseOutBack01(Mathf.Clamp01(t / .9f));
            Rect car = new Rect(shaft.x + 10f, Mathf.Lerp(frame.yMax + 40f, floorY - 180f, arrive), 150f, 180f);
            float doors = Mathf.Clamp01((t - 1f) / .25f);
            // Destination sign: a star marks the rider's floor.
            Vector2 sign = new Vector2(frame.x + 520f, frame.y + 120f);
            StoryRound(new Rect(sign.x - 44f, sign.y - 44f, 88f, 88f), StoryGold, 44f);
            StoryTransform(sign, t * 40f, Vector2.one, () =>
            {
                StoryFill(new Rect(sign.x - 26f, sign.y - 6f, 52f, 12f), StoryCream);
                StoryFill(new Rect(sign.x - 6f, sign.y - 26f, 12f, 52f), StoryCream);
            });
            DrawStoryCar(car, StoryCoral, doors, 0f);

            float hop = Mathf.Clamp01((t - 1.25f) / .45f);
            Vector2 inside = new Vector2(car.center.x, car.yMax - 16f);
            Vector2 outside = new Vector2(frame.x + 470f, floorY);
            Vector2 feet = Vector2.Lerp(inside, outside, hop) + Vector2.down * Mathf.Sin(hop * Mathf.PI) * 90f;
            float cheer = hop >= 1f ? Mathf.Abs(Mathf.Sin((t - 1.7f) * 8f)) * 22f : 0f;
            DrawStoryBean(feet + Vector2.down * cheer, 100f, StoryBeans[0], false, t);

            // Score plate in the corner, with coins arcing into it.
            Rect plate = new Rect(frame.xMax - 250f, frame.y + 40f, 210f, 90f);
            StoryRound(new Rect(plate.x, plate.y + 6f, plate.width, plate.height), StoryInk, 14f);
            StoryRound(plate, new Color32(62, 46, 65, 255), 14f);
            int coinsIn = 0;
            for (int i = 0; i < 3; i++)
            {
                float fly = Mathf.Clamp01((t - 1.75f - i * .22f) / .32f);
                if (fly >= 1f) { coinsIn++; continue; }
                if (fly <= 0f) continue;
                Vector2 from = outside + Vector2.down * 120f;
                Vector2 to = plate.center;
                Vector2 p = Vector2.Lerp(from, to, fly) + Vector2.down * Mathf.Sin(fly * Mathf.PI) * 120f;
                StoryRound(new Rect(p.x - 16f, p.y - 16f, 32f, 32f), StoryGold, 16f);
                StoryRound(new Rect(p.x - 7f, p.y - 7f, 14f, 14f), new Color32(255, 232, 150, 255), 7f);
            }
            float pop = coinsIn > 0 ? 1f + .18f * Mathf.Exp(-(t - 2.05f - (coinsIn - 1) * .22f) * 8f) : 1f;
            var scoreStyle = new GUIStyle(cardTitle) { fontSize = 46, alignment = TextAnchor.MiddleCenter };
            StoryTransform(plate.center, 0f, Vector2.one * pop, () =>
                MenuPresentation.Label(plate, new GUIContent("+" + coinsIn * 40), scoreStyle, StoryGold * GUI.color));
        }

        // Scene 5: score columns grow, the crown drops on the winner, confetti rains.
        void DrawStoryWin(Rect frame, float t)
        {
            float stage = frame.yMax - 60f;
            StoryFill(new Rect(frame.x, stage, frame.width, frame.yMax - stage), new Color32(96, 40, 62, 255));
            // A spotlight beam on the winner after the reveal.
            float reveal = Mathf.Clamp01((t - 1.9f) / .3f);
            Rect winner = new Rect(frame.center.x - 230f, stage - 170f, 140f, 170f);
            Rect loser = new Rect(frame.center.x + 90f, stage - 170f, 140f, 170f);
            if (reveal > 0f)
                StoryFill(new Rect(winner.x - 40f, frame.y, winner.width + 80f, stage - frame.y), new Color(1f, .95f, .7f, .12f * reveal));
            // Score columns behind each car.
            float grow = EaseOutBack01(Mathf.Clamp01((t - .3f) / 1.3f));
            float coralHeight = 200f * grow, tealHeight = 140f * grow;
            StoryRound(new Rect(winner.center.x - 40f, winner.y - coralHeight - 10f, 80f, coralHeight), StoryCoral * new Color(1, 1, 1, .5f), 8f);
            StoryRound(new Rect(loser.center.x - 40f, loser.y - tealHeight - 10f, 80f, tealHeight), StoryTeal * new Color(1, 1, 1, .5f), 8f);

            float bounce = reveal > 0f ? Mathf.Abs(Mathf.Sin((t - 1.9f) * 7f)) * 14f * Mathf.Exp(-(t - 1.9f)) : 0f;
            DrawStoryCar(new Rect(winner.x, winner.y - bounce, winner.width, winner.height), StoryCoral, reveal, 0f);
            float slump = reveal;
            StoryTransform(new Vector2(loser.center.x, loser.yMax), 0f, new Vector2(1f + .08f * slump, 1f - .1f * slump),
                () => DrawStoryCar(loser, StoryTeal, 0f, 0f));
            if (reveal > .5f)
                DrawStoryBean(new Vector2(winner.center.x, winner.yMax - 16f - bounce), 70f, StoryBeans[0], false, t);
            // The loser leaves the car with a box of desk things... FIRED!
            float leave = Mathf.Clamp01((t - 2.4f) / 1.2f);
            if (reveal > .5f)
            {
                Vector2 feet = new Vector2(Mathf.Lerp(loser.center.x, frame.xMax - 40f, leave), stage - Mathf.Abs(Mathf.Sin(leave * 18f)) * 6f);
                DrawStoryBean(feet, 66f, StoryBeans[1], true, t);
                if (leave > 0f)
                {
                    Rect box = new Rect(feet.x - 26f, feet.y - 44f, 52f, 34f);
                    StoryFill(box, new Color32(196, 150, 96, 255));
                    StoryFill(new Rect(box.x, box.y, box.width, 6f), new Color32(160, 116, 70, 255));
                    StoryRound(new Rect(box.x + 10f, box.y - 12f, 14f, 16f), new Color32(120, 200, 120, 255), 6f);
                }
            }
            if (t > 2.6f)
            {
                float stamp = EaseOutBack01(Mathf.Clamp01((t - 2.6f) / .25f));
                Vector2 at = new Vector2(loser.center.x + 40f, loser.y - 50f);
                StoryTransform(at, -12f, Vector2.one * Mathf.LerpUnclamped(1.8f, 1f, stamp), () =>
                {
                    StoryRound(new Rect(at.x - 82f, at.y - 30f, 164f, 60f), StoryCoral, 10f);
                    StoryRound(new Rect(at.x - 76f, at.y - 24f, 152f, 48f), StoryCream, 8f);
                    var firedStyle = new GUIStyle(cardTitle) { fontSize = 34, alignment = TextAnchor.MiddleCenter };
                    MenuPresentation.Label(new Rect(at.x - 76f, at.y - 24f, 152f, 48f), new GUIContent("FIRED!"),
                        firedStyle, StoryCoral * GUI.color);
                });
            }

            // The crown drops onto the winner.
            float drop = EaseOutBounce01(Mathf.Clamp01((t - 1.75f) / .45f));
            if (t > 1.75f)
            {
                Vector2 crown = new Vector2(winner.center.x, Mathf.Lerp(frame.y - 40f, winner.y - 30f - bounce, drop));
                StoryFill(new Rect(crown.x - 40f, crown.y, 80f, 22f), StoryGold);
                for (int i = 0; i < 3; i++)
                    StoryFill(new Rect(crown.x - 40f + i * 30f, crown.y - 22f + (i == 1 ? -8f : 0f), 20f, 24f + (i == 1 ? 8f : 0f)), StoryGold);
                StoryRound(new Rect(crown.x - 6f, crown.y + 5f, 12f, 12f), StoryCoral, 6f);
            }
            // Confetti.
            if (t > 2.1f)
            {
                Color[] colours = { StoryCoral, StoryTeal, StoryGold, StoryCream };
                for (int i = 0; i < 46; i++)
                {
                    float life = t - 2.1f - StoryHash(i) * .6f;
                    if (life <= 0f) continue;
                    float x = frame.x + 30f + StoryHash(i + 9) * (frame.width - 60f) + Mathf.Sin(life * 3f + i) * 16f;
                    float y = frame.y + life * (160f + 140f * StoryHash(i + 21));
                    if (y > stage) continue;
                    float flip = Mathf.Abs(Mathf.Cos(life * 7f + i));
                    StoryFill(new Rect(x, y, 4f + 7f * flip, 12f), colours[i % colours.Length]);
                }
            }
        }

        // ---------- Story primitives ----------
        // A lift car: trim frame, warm cabin, sliding doors, and a floor light on top.
        internal static void DrawStoryCar(Rect car, Color trim, float doorsOpen, float tilt)
        {
            StoryTransform(car.center, tilt, Vector2.one, () =>
            {
                StoryRound(new Rect(car.x - 6f, car.y - 6f, car.width + 12f, car.height + 12f), StoryInk, 14f);
                StoryRound(car, trim, 12f);
                Rect cabin = new Rect(car.x + 10f, car.y + 22f, car.width - 20f, car.height - 32f);
                StoryRound(cabin, new Color32(255, 226, 170, 255), 6f);
                float door = Mathf.Lerp(cabin.width * .5f, cabin.width * .08f, doorsOpen);
                Color doorColour = Color.Lerp(trim, StoryInk, .25f);
                StoryFill(new Rect(cabin.x, cabin.y, door, cabin.height), doorColour);
                StoryFill(new Rect(cabin.xMax - door, cabin.y, door, cabin.height), doorColour);
                StoryRound(new Rect(car.center.x - 7f, car.y + 5f, 14f, 12f), StoryGold, 6f);
            });
        }

        // A round bean rider with a face. Angry riders turn red and frown.
        internal static void DrawStoryBean(Vector2 feet, float height, Color body, bool angry, float time)
        {
            if (height <= 1f) return;
            float width = height * .66f;
            Color skin = angry ? Color.Lerp(body, StoryCoral, .55f + .2f * Mathf.Sin(time * 14f)) : body;
            Rect bean = new Rect(feet.x - width * .5f, feet.y - height, width, height);
            StoryRound(new Rect(bean.x - 3f, bean.y - 3f, bean.width + 6f, bean.height + 6f), StoryInk, width * .5f + 3f);
            StoryRound(bean, skin, width * .5f);
            float eyeY = bean.y + height * .32f;
            float eye = height * .07f;
            for (int side = -1; side <= 1; side += 2)
            {
                float ex = feet.x + side * width * .18f;
                StoryRound(new Rect(ex - eye, eyeY - eye, eye * 2f, eye * 2f), StoryInk, eye);
                StoryRound(new Rect(ex + side * width * .1f - eye, eyeY + eye * 2f, eye * 2f, eye * 1.2f),
                    new Color(1f, .5f, .55f, .55f), eye * .6f);
                if (angry)
                {
                    Vector2 brow = new Vector2(ex, eyeY - eye * 2.2f);
                    StoryTransform(brow, side * 22f, Vector2.one, () =>
                        StoryFill(new Rect(brow.x - eye * 1.8f, brow.y - eye * .4f, eye * 3.6f, eye * .8f), StoryInk));
                }
            }
            float mouthWidth = width * (angry ? .22f : .3f);
            Rect mouth = new Rect(feet.x - mouthWidth * .5f, eyeY + height * (angry ? .2f : .16f), mouthWidth, height * (angry ? .035f : .07f));
            StoryRound(mouth, StoryInk, mouth.height * .5f);
        }

        void StoryHand(Vector2 pivot, float degrees, float length, float thickness, Color colour)
            => StoryTransform(pivot, degrees, Vector2.one, () =>
                StoryFill(new Rect(pivot.x - thickness * .5f, pivot.y - length, thickness, length), colour));

        // Draws in the current (fitted) GUI space, rotated and scaled around a pivot.
        internal static void StoryTransform(Vector2 pivot, float degrees, Vector2 scale, Action draw)
        {
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = previous * Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, degrees), new Vector3(scale.x, scale.y, 1f))
                * Matrix4x4.Translate(-pivot);
            try { draw(); }
            finally { GUI.matrix = previous; }
        }

        internal static void StoryFill(Rect rect, Color colour) => MenuPresentation.Paint(rect, colour);

        internal static void StoryRound(Rect rect, Color colour, float radius)
        {
            Color tint = MenuPresentation.DisplayColor(colour) * GUI.color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, tint, 0f,
                Mathf.Min(radius, Mathf.Min(rect.width, rect.height) * .5f));
        }

        static float StoryHash(int n) => Mathf.Repeat(Mathf.Sin(n * 78.233f) * 43758.5453f, 1f);

        static float EaseOutBack01(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        static float EaseOutBounce01(float t)
        {
            const float n = 7.5625f, d = 2.75f;
            if (t < 1f / d) return n * t * t;
            if (t < 2f / d) { t -= 1.5f / d; return n * t * t + .75f; }
            if (t < 2.5f / d) { t -= 2.25f / d; return n * t * t + .9375f; }
            t -= 2.625f / d;
            return n * t * t + .984375f;
        }
    }
}
