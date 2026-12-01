using System;
using System.IO;
using CrazyElevator.Shared;
using UnityEditor;
using UnityEngine;

namespace CrazyElevator.EditorTools
{
    // Rival trickster passengers (see ElevatorManager.Rivalry.cs). Each reuses a
    // world's art-team model and adds editable accessory children, saved under
    // Assets/Prefabs/Resources so gameplay finds them by kind.
    // Accessories are placed from the model's measured head, so they sit on the
    // model; nudge them freely in the prefab afterwards.
    public static partial class PassengerPrefabBuilder
    {
        static readonly Color InkPurple = C(150, 86, 200);
        static readonly Color InkDeep = C(70, 40, 110);
        static readonly Color StarYellow = C(255, 214, 72);

        static readonly string[] RivalKinds = { "OCTOPUS", "THIEF", "COMET", "COFFEE", "BUBBLER", "CUPID", "ROBOT", "POPSTAR" };
        // Bump when the accessories change so open editors rebuild the prefabs once.
        const string RivalPrefabVersion = "RivalPassengers-v3";

        static string RivalPrefabPath(string kind) => ResourcePrefabFolder + "/Passenger-" + kind + ".prefab";

        [MenuItem("Tools/Crazy Elevator/Rebuild Rival Passengers")]
        public static void RebuildRivalPassengers()
        {
            EnsureFolder(MaterialFolder);
            materials.Clear();

            BuildRival("OCTOPUS", ConceptPrefabFolder + "/Passenger-ATLANTEAN.prefab", (root, head) =>
            {
                // A squishy octopus hood with big googly eyes and drooping tentacles.
                Vector3 top = new Vector3(head.center.x, head.max.y, head.center.z);
                float w = head.size.x, d = head.size.z;
                Sphere(root, "Octopus hood", top + V(0, -.02f, 0), V(w * 1.02f, .52f, d * 1.02f), InkPurple);
                for (int side = -1; side <= 1; side += 2)
                {
                    Sphere(root, "Octopus eye " + side, top + V(side * w * .2f, .1f, -d * .5f), V(.2f, .2f, .12f), White);
                    Sphere(root, "Octopus pupil " + side, top + V(side * w * .2f, .09f, -d * .56f), V(.09f, .1f, .05f), Ink);
                }
                for (int i = 0; i < 6; i++)
                {
                    float angle = (i + .5f) / 6f * Mathf.PI * 2f;
                    Vector3 rim = new Vector3(Mathf.Sin(angle) * w * .5f, -.24f, Mathf.Cos(angle) * d * .5f);
                    float tilt = Mathf.Atan2(rim.x, rim.z) * Mathf.Rad2Deg;
                    Capsule(root, "Octopus tentacle " + i, top + rim, V(.13f, .2f, .13f), InkPurple,
                        V(28f, tilt, 0f));
                    Sphere(root, "Octopus sucker " + i, top + rim * 1.08f + V(0, -.12f, 0), V(.06f, .06f, .06f), C(232, 190, 255));
                }
                // An ink pot ready to splat the rival.
                Vector3 hand = new Vector3(head.max.x + .05f, head.min.y - .5f, -d * .25f);
                Capsule(root, "Ink pot", hand, V(.22f, .17f, .22f), InkDeep);
                Cylinder(root, "Ink pot cork", hand + V(0, .2f, 0), V(.11f, .05f, .11f), Sand);
                Sphere(root, "Ink drip", hand + V(0, -.2f, -.06f), V(.08f, .11f, .08f), InkDeep);
            });

            BuildRival("THIEF", ResourcePrefabFolder + "/Passenger-GOBLIN.prefab", (root, head) =>
            {
                // A bandit mask, a striped beanie and a bulging loot sack.
                float w = head.size.x, d = head.size.z;
                float eyes = Mathf.Lerp(head.min.y, head.max.y, .52f);
                Vector3 face = new Vector3(head.center.x, eyes, head.min.z - .02f);
                Cube(root, "Bandit mask", face, V(w * .9f, .15f, .06f), Ink);
                for (int side = -1; side <= 1; side += 2)
                    Sphere(root, "Bandit eye hole " + side, face + V(side * w * .17f, 0, -.04f), V(.11f, .07f, .03f), White);
                Cube(root, "Bandit mask tail", new Vector3(head.max.x - .02f, eyes - .08f, head.center.z + d * .25f),
                    V(.05f, .1f, .26f), Ink, V(0, 0, -25f));
                Vector3 crown = new Vector3(head.center.x, head.max.y - .06f, head.center.z);
                Sphere(root, "Beanie", crown, V(w * .78f, .34f, d * .78f), Navy);
                Cylinder(root, "Beanie stripe", crown + V(0, -.07f, 0), V(w * .8f, .03f, d * .8f), White);
                Sphere(root, "Beanie pompom", crown + V(0, .18f, 0), V(.14f, .14f, .14f), Coral);
                Vector3 back = new Vector3(head.center.x - w * .2f, head.min.y - .45f, head.max.z + .22f);
                Sphere(root, "Loot sack", back, V(.62f, .66f, .52f), Sand);
                Sphere(root, "Loot sack knot", back + V(0, .36f, 0), V(.16f, .14f, .16f), Brown);
                Cylinder(root, "Loot coin", back + V(.18f, .08f, -.27f), V(.22f, .025f, .22f), Gold, V(90f, 0, 0));
                Cylinder(root, "Loot coin 2", back + V(-.08f, .44f, -.05f), V(.18f, .025f, .18f), Gold, V(70f, 20f, 0));
            });

            BuildRival("COMET", ResourcePrefabFolder + "/Passenger-ASTRONAUT.prefab", (root, head) =>
            {
                // A star antenna with a comet tail, and a tiny jetpack.
                Vector3 top = new Vector3(head.center.x, head.max.y, head.center.z);
                Cylinder(root, "Star antenna", top + V(0, .17f, 0), V(.04f, .17f, .04f), Gray);
                // A rounded five-point star: a chubby centre with five capsule rays,
                // facing the camera, plus a short trail of sparkles.
                Vector3 star = top + V(0, .42f, 0);
                Sphere(root, "Star centre", star, V(.2f, .2f, .1f), StarYellow);
                for (int ray = 0; ray < 5; ray++)
                {
                    float angle = 90f + ray * 72f;
                    Vector3 direction = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad), 0f);
                    Capsule(root, "Star ray " + ray, star + direction * .11f, V(.085f, .1f, .07f), StarYellow, V(0, 0, angle - 90f));
                }
                for (int spark = 0; spark < 3; spark++)
                    Sphere(root, "Star sparkle " + spark, star + V(.2f + spark * .1f, -.08f - spark * .07f, .02f),
                        Vector3.one * (.07f - spark * .015f), C(255, 238, 150));
                float back = head.max.z + .12f;
                float pack = Mathf.Lerp(0f, head.min.y, .7f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Capsule(root, "Jetpack tank " + side, new Vector3(head.center.x + side * .17f, pack, back), V(.2f, .3f, .2f), Coral);
                    Sphere(root, "Jetpack flame " + side, new Vector3(head.center.x + side * .17f, pack - .38f, back), V(.12f, .2f, .12f), StarYellow);
                }
            });

            BuildRival("COFFEE", ResourcePrefabFolder + "/Passenger-INTERVIEW.prefab", (root, head) =>
            {
                // A takeaway coffee with steam, and a little name badge.
                Vector3 hand = new Vector3(head.max.x + .08f, head.min.y - .45f, -head.size.z * .3f);
                Cylinder(root, "Coffee cup", hand, V(.24f, .2f, .24f), White);
                Cylinder(root, "Coffee sleeve", hand, V(.25f, .08f, .25f), Brown);
                Cylinder(root, "Coffee lid", hand + V(0, .21f, 0), V(.26f, .03f, .26f), C(120, 80, 60));
                for (int i = 0; i < 3; i++)
                    Sphere(root, "Coffee steam " + i, hand + V(.03f * (i - 1), .34f + i * .1f, 0), Vector3.one * (.09f - i * .015f), C(240, 240, 240));
                Cube(root, "Name badge", new Vector3(head.center.x + .14f, head.min.y - .32f, head.min.z - .02f), V(.18f, .1f, .03f), Gold);
            });

            BuildRival("BUBBLER", ConceptPrefabFolder + "/Passenger-ATLANTEAN.prefab", (root, head) =>
            {
                // Goggles, a bubble gun and a few bubbles floating up.
                float eyes = Mathf.Lerp(head.min.y, head.max.y, .55f);
                Cube(root, "Goggle band", new Vector3(head.center.x, eyes, head.center.z), V(head.size.x * 1.04f, .1f, head.size.z * 1.04f), OceanDark);
                for (int side = -1; side <= 1; side += 2)
                    Sphere(root, "Goggle " + side, new Vector3(head.center.x + side * head.size.x * .2f, eyes, head.min.z - .02f), V(.2f, .2f, .08f), Aqua);
                Vector3 gun = new Vector3(head.max.x + .05f, head.min.y - .5f, -head.size.z * .45f);
                Capsule(root, "Bubble gun", gun, V(.2f, .3f, .2f), C(255, 150, 200), V(90, 0, 0));
                Cylinder(root, "Bubble gun nozzle", gun + V(0, 0, -.38f), V(.1f, .1f, .1f), Yellow, V(90, 0, 0));
                Sphere(root, "Bubble gun tank", gun + V(0, .2f, .05f), Vector3.one * .18f, Aqua);
                for (int i = 0; i < 3; i++)
                    Sphere(root, "Bubble " + i, gun + V(-.1f * i, .45f + i * .22f, -.4f), Vector3.one * (.16f - i * .03f), C(200, 240, 255));
            });

            BuildRival("CUPID", ResourcePrefabFolder + "/Passenger-FAIRY.prefab", (root, head) =>
            {
                // A pink heart above the head and a red bow tie.
                Vector3 heart = new Vector3(head.center.x, head.max.y + .3f, head.center.z);
                Sphere(root, "Heart left", heart + V(-.08f, .05f, 0), V(.2f, .2f, .12f), C(255, 90, 150));
                Sphere(root, "Heart right", heart + V(.08f, .05f, 0), V(.2f, .2f, .12f), C(255, 90, 150));
                Cube(root, "Heart point", heart + V(0, -.06f, 0), V(.18f, .18f, .11f), C(255, 90, 150), V(0, 0, 45f));
                Vector3 neck = new Vector3(head.center.x, head.min.y - .05f, head.min.z - .02f);
                Cube(root, "Bow left", neck + V(-.09f, 0, 0), V(.14f, .1f, .04f), Coral, V(0, 0, 20f));
                Cube(root, "Bow right", neck + V(.09f, 0, 0), V(.14f, .1f, .04f), Coral, V(0, 0, -20f));
                Sphere(root, "Bow knot", neck, Vector3.one * .06f, Coral);
            });

            BuildRival("ROBOT", ResourcePrefabFolder + "/Passenger-ASTRONAUT.prefab", (root, head) =>
            {
                // An antenna, a visor and a red horseshoe magnet.
                Vector3 top = new Vector3(head.center.x, head.max.y, head.center.z);
                Cylinder(root, "Robot antenna", top + V(0, .15f, 0), V(.04f, .15f, .04f), Gray);
                Sphere(root, "Robot antenna light", top + V(0, .34f, 0), Vector3.one * .12f, Coral);
                float eyes = Mathf.Lerp(head.min.y, head.max.y, .5f);
                Cube(root, "Robot visor", new Vector3(head.center.x, eyes, head.min.z - .02f), V(head.size.x * .7f, .12f, .05f), Aqua);
                Vector3 magnet = new Vector3(head.max.x + .1f, head.min.y - .45f, -head.size.z * .3f);
                Cube(root, "Magnet left arm", magnet + V(-.12f, .1f, 0), V(.09f, .3f, .1f), C(230, 60, 60));
                Cube(root, "Magnet right arm", magnet + V(.12f, .1f, 0), V(.09f, .3f, .1f), C(230, 60, 60));
                Cube(root, "Magnet base", magnet + V(0, -.07f, 0), V(.33f, .09f, .1f), C(230, 60, 60));
                Cube(root, "Magnet tip left", magnet + V(-.12f, .28f, 0), V(.1f, .07f, .11f), Gray);
                Cube(root, "Magnet tip right", magnet + V(.12f, .28f, 0), V(.1f, .07f, .11f), Gray);
            });

            BuildRival("POPSTAR", ResourcePrefabFolder + "/Passenger-ALIEN.prefab", (root, head) =>
            {
                // Star sunglasses and a microphone.
                float eyes = Mathf.Lerp(head.min.y, head.max.y, .5f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 lens = new Vector3(head.center.x + side * head.size.x * .2f, eyes, head.min.z - .03f);
                    Cube(root, "Star lens " + side, lens, V(.17f, .17f, .04f), StarYellow);
                    Cube(root, "Star lens point " + side, lens, V(.17f, .17f, .04f), StarYellow, V(0, 0, 45f));
                }
                Cube(root, "Glasses bridge", new Vector3(head.center.x, eyes, head.min.z - .03f), V(.12f, .03f, .03f), Ink);
                Vector3 mic = new Vector3(head.max.x + .05f, head.min.y - .35f, -head.size.z * .35f);
                Cylinder(root, "Mic handle", mic, V(.07f, .16f, .07f), Ink, V(0, 0, 20f));
                Sphere(root, "Mic head", mic + V(-.06f, .18f, 0), Vector3.one * .15f, Gray);
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Rebuilt passenger prefabs: Inky, Pip, Cosmo, Coffee Intern, Bubbles, Cupid, Robo, Popstar.");
        }

        static void BuildRival(string kind, string sourcePath, Action<Transform, Bounds> addAccessories)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath) == null)
                throw new InvalidOperationException("Missing source passenger prefab: " + sourcePath);
            GameObject root = PrefabUtility.LoadPrefabContents(sourcePath);
            try
            {
                root.name = "Passenger-" + kind;
                PassengerView view = root.GetComponent<PassengerView>();
                if (view == null) throw new InvalidOperationException("Missing PassengerView: " + sourcePath);
                view.kind = kind;
                view.data = null;
                // Start from the bare model: drop accessories inherited from the source.
                Transform model = root.transform.Find("Artist model");
                if (model == null) throw new InvalidOperationException("Missing Artist model: " + sourcePath);
                for (int i = root.transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = root.transform.GetChild(i);
                    if (child == model || child.GetComponent<TextMesh>() != null) continue;
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                }

                Bounds head = MeasureHead(root.transform, model);
                addAccessories(root.transform, head);
                Bounds all = MeasureAll(root.transform);
                float labelHeight = all.max.y + .22f;
                view.patienceBarHeight = labelHeight;
                if (view.destination != null) view.destination.transform.localPosition = V(0, labelHeight + .12f, 0);
                if (view.speech != null) view.speech.transform.localPosition = V(0, labelHeight + .42f, 0);
                string path = RivalPrefabPath(kind);
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
                if (saved == null)
                    throw new InvalidOperationException("Could not save passenger prefab: " + path);
                AssetDatabase.SetLabels(saved, new[] { RivalPrefabVersion });
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // Bounds (in root space) of the model's vertices in its top 38%: the head.
        static Bounds MeasureHead(Transform root, Transform model)
        {
            Bounds body = MeasureRenderers(root, model);
            float cut = Mathf.Lerp(body.min.y, body.max.y, .62f);
            bool found = false;
            Bounds head = default;
            void Add(Transform owner, Mesh mesh)
            {
                if (mesh == null) return;
                foreach (Vector3 vertex in mesh.vertices)
                {
                    Vector3 point = root.InverseTransformPoint(owner.TransformPoint(vertex));
                    if (point.y < cut) continue;
                    if (!found) { head = new Bounds(point, Vector3.zero); found = true; }
                    else head.Encapsulate(point);
                }
            }
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true)) Add(filter.transform, filter.sharedMesh);
            foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                Add(skin.transform, skin.sharedMesh);
            if (found) return head;
            // Unreadable mesh: fall back to the top of the renderer bounds.
            return new Bounds(new Vector3(body.center.x, Mathf.Lerp(cut, body.max.y, .5f), body.center.z),
                new Vector3(body.size.x * .8f, body.max.y - cut, body.size.z * .8f));
        }

        static Bounds MeasureAll(Transform root) => MeasureRenderers(root, root);

        static Bounds MeasureRenderers(Transform root, Transform under)
        {
            bool found = false;
            Bounds bounds = new Bounds(Vector3.up, Vector3.one);
            foreach (Renderer renderer in under.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.GetComponent<TextMesh>() != null) continue;
                Bounds world = renderer.bounds;
                Vector3 min = world.min, max = world.max;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y,
                        (i & 4) == 0 ? min.z : max.z);
                    Vector3 local = root.InverseTransformPoint(corner);
                    if (!found) { bounds = new Bounds(local, Vector3.zero); found = true; }
                    else bounds.Encapsulate(local);
                }
            }
            return bounds;
        }

        // Builds the tricksters once, right after the scripts first compile,
        // so the team does not need to run the menu item by hand.
        [InitializeOnLoadMethod]
        static void BuildMissingRivalPassengers()
        {
            if (Application.isBatchMode) return;
            // Also retry when leaving Play mode: a compile that lands while
            // entering Play mode skips the build below.
            EditorApplication.playModeStateChanged -= RetryAfterPlayMode;
            EditorApplication.playModeStateChanged += RetryAfterPlayMode;
            ScheduleRivalBuild();
        }

        static void RetryAfterPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode) ScheduleRivalBuild();
        }

        static void ScheduleRivalBuild()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                bool missing = false;
                foreach (string kind in RivalKinds)
                {
                    string path = RivalPrefabPath(kind);
                    GameObject saved = File.Exists(path) ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
                    missing |= saved == null || Array.IndexOf(AssetDatabase.GetLabels(saved), RivalPrefabVersion) < 0;
                }
                if (!missing) return;
                try { RebuildRivalPassengers(); }
                catch (Exception error) { Debug.LogError("Could not build rival passengers: " + error); }
            };
        }
    }
}
