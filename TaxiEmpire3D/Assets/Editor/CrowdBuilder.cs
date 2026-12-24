using System.Collections.Generic;
using System.Linq;
using TaxiEmpire.Online;
using TaxiEmpire.People;
using TaxiEmpire.Taxi;
using TaxiEmpire.Traffic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace TaxiEmpire.EditorTools
{
    /// <summary>Prefabs of everyone else on the street: traffic cars, pedestrians and passengers.</summary>
    public static class CrowdBuilder
    {
        private const string PrefabFolder = "Assets/Prefabs/Crowd";
        private const string MeshFolder = "Assets/Art/Generated";

        // ------------------------------------------------------------ cars
        private static readonly (string name, float front, float rear, float radius, float track, float half, float width, float height, float lamp, float tail)[] Cars =
        {
            ("Npc_Sedan", 1.38f, -1.38f, 0.33f, 0.79f, 2.33f, 0.925f, 1.46f, 0.61f, 0.77f),
            ("Npc_Hatch", 1.22f, -1.22f, 0.32f, 0.76f, 1.99f, 0.89f, 1.555f, 0.66f, 0.83f),
            ("Npc_Suv", 1.40f, -1.40f, 0.38f, 0.83f, 2.28f, 0.97f, 1.775f, 0.85f, 0.96f),
            ("Npc_Van", 1.58f, -1.50f, 0.34f, 0.85f, 2.48f, 0.99f, 2.075f, 0.83f, 0.93f),
        };

        public static GameObject[] BuildCars(int layer, int nightLayer)
        {
            EnsureFolders();
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.TrafficModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            var result = new List<GameObject>();
            foreach (var spec in Cars)
            {
                var root = new GameObject(spec.name) { layer = layer };
                GameObject body = Copy(kit[spec.name], "Body", root.transform);
                Copy(kit[spec.name + "_Cabin"], "Cabin", root.transform);

                var wheels = new Transform[4];
                for (int k = 0; k < 4; k++)
                {
                    float x = k % 2 == 0 ? -spec.track : spec.track;
                    GameObject wheel = Copy(kit["NpcWheel"], "Wheel_" + k, root.transform);
                    wheel.transform.localPosition = new Vector3(x, spec.radius, k < 2 ? spec.front : spec.rear);
                    wheel.transform.localScale = Vector3.one * spec.radius;
                    wheels[k] = wheel.transform;
                }

                var rigid = root.AddComponent<Rigidbody>();
                rigid.mass = 1300f;
                rigid.isKinematic = true;
                rigid.interpolation = RigidbodyInterpolation.Interpolate;
                rigid.linearDamping = 0.5f;
                rigid.angularDamping = 1.2f;
                rigid.centerOfMass = new Vector3(0f, 0.35f, 0f);
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, spec.height * 0.5f + 0.02f, 0f);
                box.size = new Vector3(spec.width * 1.96f, spec.height - 0.06f, spec.half * 2f);

                var car = root.AddComponent<NpcCar>();
                car.halfLength = spec.half;
                car.wheelRadius = spec.radius;
                car.wheels = wheels;
                car.body = body.GetComponent<Renderer>();
                car.tailOn = ArtPipeline.Material("NpcTaillightOn");
                car.leftSignal = Signals(root.transform, -1f, spec);
                car.rightSignal = Signals(root.transform, 1f, spec);

                GameObject beam = LampKit.Beam(root.transform, new Vector2(10f, 20f), ArtPipeline.Material("HeadBeam")).gameObject;
                beam.transform.localPosition = new Vector3(0f, 0.14f, spec.half + 9.8f);

                // two round lenses in a dark housing on each side instead of a bright rectangle
                var shell = body.GetComponent<MeshFilter>();
                int headSlot = CarPrefabBuilder.SlotOf(car.body, "NpcHeadlight"), tailSlot = CarPrefabBuilder.SlotOf(car.body, "NpcTaillight");
                Bounds front = LampKit.LampArea(root.transform, shell, headSlot, 1f, 0f);
                Bounds rear = LampKit.LampArea(root.transform, shell, tailSlot, -1f, 0f);
                float lens = Mathf.Min(front.extents.y * 0.80f, front.extents.x * 0.42f);
                Debug.Log($"[TaxiEmpire] {spec.name}: headlamp {front.center} size {front.size}, lens {lens:F3}");
                LampKit.Lamp inner = LampKit.OnBody(root.transform, shell, front.center.x - front.extents.x * 0.45f, front.center.y, 1f);
                LampKit.Lamp outer = LampKit.OnBody(root.transform, shell, front.center.x + front.extents.x * 0.45f, front.center.y, 1f);
                LampKit.Lamp tail = LampKit.OnBody(root.transform, shell, rear.center.x, rear.center.y, -1f);
                float round = Mathf.Min(rear.extents.y * 0.80f, rear.extents.x * 0.42f);
                LampKit.Lamp tailIn = LampKit.OnBody(root.transform, shell, rear.center.x - rear.extents.x * 0.45f, rear.center.y, -1f);
                LampKit.Lamp tailOut = LampKit.OnBody(root.transform, shell, rear.center.x + rear.extents.x * 0.45f, rear.center.y, -1f);
                Material[] coat = car.body.sharedMaterials;
                coat[headSlot] = ArtPipeline.Material("CarLampGlass");
                coat[tailSlot] = ArtPipeline.Material("CarTaillight");
                car.body.sharedMaterials = coat;
                car.lenses = LampKit.Show("Lenses", root.transform, LampKit.Lenses($"Lenses_{spec.name}",
                        (lens, new[] { inner, outer, inner.Mirrored, outer.Mirrored }), (round, new[] { tailIn, tailOut, tailIn.Mirrored, tailOut.Mirrored })),
                    ArtPipeline.Material("NpcHeadlight"), ArtPipeline.Material("NpcTaillight"));
                var middle = new LampKit.Lamp((inner.At + outer.At) * 0.5f, inner.Out);
                car.glare = LampKit.Show("Glare", root.transform,
                    LampKit.Glare($"Glare_{spec.name}", new[] { middle, middle.Mirrored }, new[] { tail, tail.Mirrored }),
                    ArtPipeline.Material("GlareHead"), ArtPipeline.Material("GlareTail"));
                car.brakeGlow = ArtPipeline.Material("GlareBrake");

                // the glasshouse tells where the driver sits: its bottom is the belt line, its front the base of the windscreen
                Bounds glass = kit[spec.name + "_Cabin"].sharedMesh.bounds;
                Debug.Log($"[TaxiEmpire] {spec.name}: belt {glass.min.y:F2}, windscreen {glass.max.z:F2}, roof {glass.max.y:F2}");
                GameObject driver = Driver(layer, ArtPipeline.Material("People_0"), glass.min.y, glass.max.z, glass.max.y);
                driver.transform.SetParent(root.transform, false);
                car.driver = driver.GetComponent<CarDriver>();

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                beam.layer = car.glare.gameObject.layer = nightLayer;
                result.Add(Save(root));
            }
            return result.ToArray();
        }

        private static GameObject Signals(Transform root, float side,
            (string name, float front, float rear, float radius, float track, float half, float width, float height, float lamp, float tail) spec)
        {
            var group = new GameObject(side < 0f ? "SignalLeft" : "SignalRight");
            group.transform.SetParent(root, false);
            (float y, float z)[] spots = { (spec.lamp - 0.09f, spec.half - 0.17f), (spec.tail - 0.09f, -spec.half + 0.15f) };
            foreach ((float y, float z) in spots)
            {
                GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(lamp.GetComponent<Collider>());
                lamp.transform.SetParent(group.transform, false);
                lamp.transform.localPosition = new Vector3(side * (spec.width - 0.10f), y, z);
                lamp.transform.localScale = new Vector3(0.18f, 0.08f, 0.18f);
                Plain(lamp, ArtPipeline.Material("CarSignal"));
            }
            group.SetActive(false);
            return group;
        }

        private static void Plain(GameObject go, Material material)
        {
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static GameObject Copy(MeshFilter source, string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            return go;
        }

        // ------------------------------------------------------------ drivers
        /// <summary>A man at the wheel of a car whose belt line, windscreen base and roof are given in the car's space.</summary>
        public static GameObject Driver(int layer, Material outfit, float belt, float windscreen, float roof)
        {
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.PeopleModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            const float scale = 0.9f, hipJoint = 0.93f;
            GameObject person = Person(kit, "Man", layer);
            person.name = "Driver";
            float hipsY = belt - 0.27f, hipsZ = windscreen - 1.24f;
            Vector3 root = new(-0.36f, hipsY - hipJoint * scale, hipsZ);
            person.transform.localPosition = root;
            person.transform.localScale = Vector3.one * scale;
            var animator = person.GetComponent<PersonAnimator>();
            animator.skin.sharedMaterial = outfit;
            animator.ownView = OwnView(((SkinnedMeshRenderer)animator.skin).sharedMesh);
            animator.skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var driver = person.AddComponent<CarDriver>();
            driver.wheelCenter = new Vector3(-0.36f, belt + 0.03f, windscreen - 0.615f);

            foreach (Transform t in person.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return person;
        }

        /// <summary>The same person without head, neck and chest: from their own eyes those only get in the way.</summary>
        private static Mesh OwnView(Mesh whole)
        {
            string path = $"{MeshFolder}/{whole.name}OwnView.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            EditorUtility.CopySerialized(whole, mesh);
            mesh.name = whole.name + "OwnView";
            BoneWeight[] weights = whole.boneWeights;
            int[] all = whole.triangles;
            var kept = new List<int>();
            for (int k = 0; k < all.Length; k += 3)
                if (Enumerable.Range(k, 3).All(i => weights[all[i]].boneIndex0 is not (ChestBone or HeadBone))) kept.AddRange(new[] { all[k], all[k + 1], all[k + 2] });
            mesh.SetTriangles(kept, 0);
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>Another player's taxi: the body comes at runtime, the shared cabin, a driver and a name tag are here.</summary>
        public static GameObject BuildRemoteCar(int layer)
        {
            EnsureFolders();
            var root = new GameObject("RemoteCar") { layer = layer };
            var rigid = root.AddComponent<Rigidbody>();
            rigid.isKinematic = true;
            rigid.interpolation = RigidbodyInterpolation.Interpolate;
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.78f, 0f);
            box.size = new Vector3(1.8f, 1.4f, 4.6f);
            // the shared cabin is stretched to each body, the driver and his wheel are only scaled evenly (see CarSkin.Fit)
            var tub = new GameObject("Tub").transform;
            tub.SetParent(root.transform, false);
            var crew = new GameObject("Crew").transform;
            crew.SetParent(root.transform, false);
            var cabin = (GameObject)PrefabUtility.InstantiatePrefab(CarPrefabBuilder.CabinPrefab, tub);
            PrefabUtility.UnpackPrefabInstance(cabin, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            cabin.transform.Find("SteeringWheel").SetParent(crew, true);
            GameObject driver = Driver(layer, ArtPipeline.Material("People_3"), 0.90f, 1.00f, 1.40f);
            driver.transform.SetParent(crew, false);

            var tag = new GameObject("NameTag", typeof(Canvas));
            tag.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)tag.transform;
            rect.SetParent(root.transform, false);
            rect.sizeDelta = new Vector2(640f, 96f);
            rect.localPosition = new Vector3(0f, 2.3f, 0f);
            rect.localScale = Vector3.one * 0.005f;
            UiKit.Box("Back", rect, UiKit.Center, Vector2.zero, new Vector2(560f, 88f), new Color(0.05f, 0.07f, 0.10f, 0.72f)).raycastTarget = false;
            Text label = UiKit.Label("Name", rect, UiKit.Center, Vector2.zero, new Vector2(540f, 80f), 58);
            label.color = UiKit.Accent;

            var remote = root.AddComponent<RemoteCar>();
            (remote.driver, remote.cabin, remote.label, remote.labelRoot) = (driver.GetComponent<CarDriver>(), cabin, label, rect);
            (remote.tub, remote.crew) = (tub, crew);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return Save(root);
        }

        // ------------------------------------------------------------ people
        private static readonly (string part, string parent)[] Skeleton =
        {
            ("Pelvis", null), ("Chest", "Pelvis"), ("Head", "Chest"),
            ("UpperArm_L", "Chest"), ("LowerArm_L", "UpperArm_L"), ("UpperArm_R", "Chest"), ("LowerArm_R", "UpperArm_R"),
            ("Thigh_L", "Pelvis"), ("Shin_L", "Thigh_L"), ("Foot_L", "Shin_L"),
            ("Thigh_R", "Pelvis"), ("Shin_R", "Thigh_R"), ("Foot_R", "Shin_R"),
        };

        public static (GameObject[] pedestrians, GameObject[] passengers) BuildPeople(int layer)
        {
            EnsureFolders();
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.PeopleModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            var walkers = new List<GameObject>();
            var clients = new List<GameObject>();
            foreach (string kind in new[] { "Man", "Woman" })
            {
                GameObject walker = Person(kit, kind, layer);
                walker.name = "Pedestrian_" + kind;
                walker.AddComponent<Pedestrian>();
                var body = walker.AddComponent<CapsuleCollider>();
                body.isTrigger = true;
                body.center = Vector3.up * 0.9f;
                body.height = 1.8f;
                body.radius = 0.32f;
                var rigid = walker.AddComponent<Rigidbody>();
                rigid.isKinematic = true;
                walkers.Add(Save(walker));

                GameObject client = Person(kit, kind, layer);
                client.name = "Passenger_" + kind;
                client.AddComponent<Passenger>();
                clients.Add(Save(client));
            }
            return (walkers.ToArray(), clients.ToArray());
        }

        /// <summary>Merges the limb meshes into one skinned mesh, each limb bound rigidly to its joint.</summary>
        private const float NeckFrom = 1.445f;
        private const int ChestBone = 1, HeadBone = 2;

        private static GameObject Person(Dictionary<string, MeshFilter> kit, string kind, int layer)
        {
            var root = new GameObject(kind) { layer = layer };
            var bones = new Dictionary<string, Transform>();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var triangles = new List<int>();
            var bind = new List<Matrix4x4>();
            for (int b = 0; b < Skeleton.Length; b++)
            {
                (string part, string parent) = Skeleton[b];
                MeshFilter source = kit[kind + "_" + part];
                Matrix4x4 toModel = source.transform.root.worldToLocalMatrix * source.transform.localToWorldMatrix;
                var bone = new GameObject(part) { layer = layer }.transform;
                bone.SetParent(root.transform, false);
                bone.position = toModel.MultiplyPoint3x4(Vector3.zero);
                if (parent != null) bone.SetParent(bones[parent], true);
                bones[part] = bone;
                bind.Add(bone.worldToLocalMatrix * root.transform.localToWorldMatrix);

                Mesh mesh = source.sharedMesh;
                int start = vertices.Count;
                foreach (Vector3 v in mesh.vertices) vertices.Add(toModel.MultiplyPoint3x4(v));
                foreach (Vector3 n in mesh.normals) normals.Add(toModel.MultiplyVector(n).normalized);
                uvs.AddRange(mesh.uv);
                // the neck turns with the head, and hides with it in front of the driver's own eyes
                for (int k = 0; k < mesh.vertexCount; k++)
                    weights.Add(new BoneWeight { boneIndex0 = part == "Chest" && vertices[start + k].y > NeckFrom ? HeadBone : b, weight0 = 1f });
                foreach (int t in mesh.triangles) triangles.Add(start + t);
            }

            string path = $"{MeshFolder}/{kind}.asset";
            Mesh merged = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = merged == null;
            if (isNew) merged = new Mesh { name = kind };
            merged.Clear();
            merged.SetVertices(vertices);
            merged.SetNormals(normals);
            merged.SetUVs(0, uvs);
            merged.boneWeights = weights.ToArray();
            merged.bindposes = bind.ToArray();
            merged.SetTriangles(triangles, 0);
            merged.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(merged, path);
            else EditorUtility.SetDirty(merged);

            var skin = new GameObject("Skin") { layer = layer }.AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(root.transform, false);
            skin.sharedMesh = merged;
            skin.bones = Skeleton.Select(s => bones[s.part]).ToArray();
            skin.rootBone = bones["Pelvis"];
            skin.localBounds = new Bounds(Vector3.zero, new Vector3(1.8f, 2.4f, 1.8f));
            skin.sharedMaterial = ArtPipeline.Material("People_0");
            skin.quality = SkinQuality.Bone1;

            var person = root.AddComponent<PersonAnimator>();
            person.skin = skin;
            (person.hips, person.chest, person.head) = (bones["Pelvis"], bones["Chest"], bones["Head"]);
            (person.upperArmL, person.lowerArmL, person.upperArmR, person.lowerArmR) =
                (bones["UpperArm_L"], bones["LowerArm_L"], bones["UpperArm_R"], bones["LowerArm_R"]);
            (person.thighL, person.shinL, person.footL) = (bones["Thigh_L"], bones["Shin_L"], bones["Foot_L"]);
            (person.thighR, person.shinR, person.footR) = (bones["Thigh_R"], bones["Shin_R"], bones["Foot_R"]);
            return root;
        }

        internal static void EnsureFolders()
        {
            System.IO.Directory.CreateDirectory(PrefabFolder);
            System.IO.Directory.CreateDirectory(MeshFolder);
            AssetDatabase.Refresh();
        }

        private static GameObject Save(GameObject root)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{root.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
