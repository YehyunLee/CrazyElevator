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

        static readonly string[] RivalKinds = { "OCTOPUS", "THIEF", "COMET" };
        // Bump when the accessories change so open editors rebuild the prefabs once.
        const string RivalPrefabVersion = "RivalPassengers-v2";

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

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Rebuilt rival passenger prefabs: Inky (OCTOPUS), Pip (THIEF), Cosmo (COMET).");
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
