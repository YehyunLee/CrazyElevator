using System;
using System.IO;
using UnityEngine;

namespace CrazyElevator.Trailer
{
    // Settings for one trailer take. Read from the JSON file passed as
    // "-trailer <path>" on the player's command line.
    [Serializable]
    public sealed class TrailerConfig
    {
        public string outDir = "";
        public string take = "take";
        public int world = 0;            // 0 office, 1 candy, 2 underwater, 3 forest, 4 space
        public int round = 3;            // 2+ has a VIP, 3 adds the shared world event
        public int seed = 1;
        public int fps = 60;             // game steps per second, and the video frame rate
        public int width = 1920;
        public int height = 1080;
        public float captureSeconds = 96f;
        public float postRollSeconds = 3f;
        public float recordFrom = 0f;    // seconds after the countdown starts; earlier frames run unrecorded
        public float recordTo = 0f;      // 0 = to the end
        // In-engine speed ramp: video frame -> game speed, linear between keys (1 = normal).
        public int[] speedFrames = new int[0];
        public float[] speedValues = new float[0];
        public string[] rigs = { "game" };
        public float quality = 72f;      // VideoToolbox constant quality (higher is better)
        public bool hideText = true;
        // Screen mode: record the real window (HUD, menus, cards, cutaways) instead of trailer cameras.
        public bool screen = false;
        public bool screenFlip = true;
        public string startOn = "countdown";   // "countdown", "match" (world reveal) or "boot" (title)
        public bool title = false;             // boot into the title screen instead of a match
        public bool cards = false;             // show the passenger cards before the round
        public float cardSeconds = 6f;
        public bool cutaways = false;          // passenger ability cutaways
        public bool vipIntro = false;
        public string ffmpeg = "/Users/yehyunlee/miniconda3/bin/ffmpeg";
        public bool quitWhenDone = true;
        // Lens and distance per rig, so a take can be re-shot with another lens.
        public float chaseDistance = 15f;
        public float chaseFov = 36f;
        public float chaseHeight = -1.5f;
        public float chaseSide = -3.5f;
        public float rideDistance = 11f;
        public float rideSide = -6.5f;
        public float rideHeight = 1.0f;
        public float rideFov = 42f;
        public float lowDistance = 20f;
        public float lowHeight = 5f;
        public float lowFov = 46f;
        public float wideFov = 22f;
        public float orbitRadius = 24f;
        public float orbitFov = 32f;
        public float orbitYaw = 32f;
        public float orbitPitch = 10f;   // degrees above the car
        // Fixed fly-by camera in shaft space that pans to keep a car in frame.
        public float[] flybyPos = { 0f, 20f, -16f };
        public float flybyFov = 40f;
        // Crane: from high above the world down to the start line, then a two-shot.
        public float craneSeconds = 6f;
        public float craneYaw = 0f;      // degrees the crane swings around the tower while it descends
        public float craneHeight = 6f;   // start height above the top floor
        public bool flybyRival = false;
    }

    // Trailer-capture switches. Only this capture project uses them; the
    // shipped game never starts with "-trailer".
    public static class TrailerHooks
    {
        static bool parsed;
        static bool active;
        static TrailerConfig config = new TrailerConfig();

        public static bool Active { get { Parse(); return active; } }
        public static TrailerConfig Config { get { Parse(); return config; } }
        public static int Seed => Active ? Config.seed : Environment.TickCount;

        static void Parse()
        {
            if (parsed) return;
            parsed = true;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] != "-trailer") continue;
                config = JsonUtility.FromJson<TrailerConfig>(File.ReadAllText(args[i + 1]));
                active = true;
            }
        }
    }
}

namespace CrazyElevator.Trailer
{
    // Unity's capture clock fixes Time.deltaTime but not the unscaled clock.
    // The game reads the unscaled clock for its countdown, lane changes and
    // hit-stop, so during a take it must follow the capture clock as well.
    public static class TrailerTime
    {
        static int clockFrame = -1;
        static double clock;
        static float scale = 1f;
        static bool Fixed => TrailerHooks.Active && UnityEngine.Time.captureDeltaTime > 0f;

        // The director slows the whole game (including this clock) for in-engine slow motion.
        public static float Scale
        {
            get => scale;
            set { Advance(); scale = value; }
        }

        static void Advance()
        {
            int frame = UnityEngine.Time.frameCount;
            if (frame == clockFrame) return;
            if (clockFrame >= 0) clock += (frame - clockFrame) * (double)UnityEngine.Time.captureDeltaTime * scale;
            clockFrame = frame;
        }

        public static float UnscaledDeltaTime => Fixed
            ? UnityEngine.Time.captureDeltaTime * scale : UnityEngine.Time.unscaledDeltaTime;

        public static float UnscaledTime
        {
            get
            {
                if (!Fixed) return UnityEngine.Time.unscaledTime;
                Advance();
                return (float)clock;
            }
        }
    }
}
