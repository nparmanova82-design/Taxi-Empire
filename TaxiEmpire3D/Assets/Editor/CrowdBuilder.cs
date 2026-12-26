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
            ("Npc_Bus", 2.35f, -2.15f, 0.42f, 0.98f, 4.3f, 1.15f, 2.95f, 0.70f, 0.86f),
        };

        /// <summary>How many of twenty-odd cars in the street are this one.</summary>
        private static readonly Dictionary<string, int> Share = new()
        {
            ["cobalt"] = 4, ["gentra"] = 4, ["nexia3"] = 3, ["nexia2"] = 3, ["lacetti"] = 2, ["matiz"] = 2, ["spark"] = 3, ["onix"] = 2,
            ["monza"] = 1, ["malibu2"] = 1, ["songplus"] = 1, ["tahoe"] = 1,
        };

        /// <summary>The cars of real streets: light copies of the dealership's own models. Common ones are listed several times.</summary>
        private static IEnumerable<GameObject> BuildRealCars(int layer, int nightLayer)
        {
            foreach (ArtPipeline.ShopCar spec in ArtPipeline.ShopCars())
            {
                if (!spec.traffic) continue;
                string name = "Npc_" + spec.id;
                Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.TrafficCar(spec.id))
                    .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
                var root = new GameObject(name) { layer = layer };
                GameObject body = Copy(kit[name], "Body", root.transform);
                Copy(kit[name + "_Cabin"], "Cabin", root.transform).GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var wheels = new Transform[4];
                for (int k = 0; k < 4; k++)
                {
                    wheels[k] = Copy(kit[name + "_Wheel"], "Wheel_" + k, root.transform).transform;
                    wheels[k].localPosition = new Vector3(k % 2 == 0 ? -spec.track : spec.track, spec.wheel, -spec.axles[k / 2]);
                }
                Physics(root, 1300f, new Vector3(0f, spec.height * 0.5f + 0.06f, (-spec.front - spec.rear) * 0.5f),
                    new Vector3(spec.halfWidth * 1.96f, spec.height - 0.14f, spec.rear - spec.front));

                var car = root.AddComponent<NpcCar>();
                (car.halfLength, car.wheelRadius, car.wheels, car.engine) = (Mathf.Max(-spec.front, spec.rear), spec.wheel, wheels, spec.id);
                car.body = car.lenses = body.GetComponent<Renderer>();
                car.tailOn = ArtPipeline.Material("NpcTaillightOn");
                GameObject beam = LampKit.Beam(root.transform, new Vector2(10f, 20f), ArtPipeline.Material("HeadBeam")).gameObject;
                beam.transform.localPosition = new Vector3(0f, 0.14f, -spec.front + 9.8f);

                var shell = body.GetComponent<MeshFilter>();
                int headSlot = CarPrefabBuilder.SlotOf(car.body, "NpcHeadlight");
                car.paintSlot = CarPrefabBuilder.SlotOf(car.body, "CarPaint");
                car.tailSlot = CarPrefabBuilder.SlotOf(car.body, "NpcTaillight");
                var wreck = root.AddComponent<NpcWreck>();
                (wreck.shell, wreck.glass, wreck.trimSlot) = (shell, root.transform.Find("Cabin").GetComponent<MeshFilter>(), CarPrefabBuilder.SlotOf(car.body, "CarTrim"));
                (wreck.clear, wreck.belt, wreck.frontArch, wreck.rearArch) =
                    (spec.clear, spec.belt, -spec.axles[0] - spec.wheel - 0.09f, -spec.axles[1] + spec.wheel + 0.07f);
                Bounds front = LampKit.LampArea(root.transform, shell, headSlot, 1f, spec.lamp - 0.03f);
                Bounds rear = LampKit.LampArea(root.transform, shell, car.tailSlot, -1f, 0f);
                rear = LampKit.LampArea(root.transform, shell, car.tailSlot, -1f, rear.max.y - 0.3f);
                foreach (float side in new[] { -1f, 1f })
                {
                    Mesh patch = LampKit.Patch($"Signal_{name}_{(side < 0f ? "L" : "R")}", root.transform, shell, side,
                        (headSlot, 1f, front.center.x + front.extents.x * 0.35f), (car.tailSlot, -1f, rear.center.x + rear.extents.x * 0.50f));
                    GameObject signal = LampKit.Show(side < 0f ? "SignalLeft" : "SignalRight", root.transform, patch, ArtPipeline.Material("CarSignal")).gameObject;
                    signal.SetActive(false);
                    if (side < 0f) car.leftSignal = signal;
                    else car.rightSignal = signal;
                }
                LampKit.Lamp head = LampKit.OnBody(root.transform, shell, front.center.x, front.center.y, 1f);
                LampKit.Lamp tail = LampKit.OnBody(root.transform, shell, rear.center.x, rear.center.y, -1f);
                car.glare = LampKit.Show("Glare", root.transform, LampKit.Glare($"Glare_{name}", new[] { head, head.Mirrored }, new[] { tail, tail.Mirrored }),
                    ArtPipeline.Material("GlareHead"), ArtPipeline.Material("GlareTail"));
                car.brakeGlow = ArtPipeline.Material("GlareBrake");
                car.plates = LampKit.Show("Plates", root.transform, LampKit.Plates("Plates_" + name, spec.plateFront, spec.plateRear, 0), ArtPipeline.Material("Plates"))
                    .GetComponent<MeshFilter>();

                GameObject driver = Driver(layer, ArtPipeline.Material("People_0"), spec.belt, spec.glassBase[2], spec.roof, spec.id is "spark" or "matiz" ? "Woman" : "Man");
                driver.transform.SetParent(root.transform, false);
                car.driver = driver.GetComponent<CarDriver>();
                car.driver.floor = Mathf.Max(car.driver.floor, shell.sharedMesh.bounds.min.y + 0.06f);
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                beam.layer = car.glare.gameObject.layer = nightLayer;
                GameObject saved = Save(root);
                for (int k = 0; k < Share[spec.id]; k++) yield return saved;
            }
        }

        private static Rigidbody Physics(GameObject root, float mass, Vector3 middle, Vector3 size)
        {
            var rigid = root.AddComponent<Rigidbody>();
            rigid.mass = mass;
            rigid.isKinematic = true;
            rigid.interpolation = RigidbodyInterpolation.Interpolate;
            rigid.linearDamping = 0.5f;
            rigid.angularDamping = 1.2f;
            rigid.centerOfMass = new Vector3(0f, 0.35f, 0f);
            var box = root.AddComponent<BoxCollider>();
            (box.center, box.size) = (middle, size);
            return rigid;
        }

        /// <summary>Traffic cars; the last one is the bus.</summary>
        public static GameObject[] BuildCars(int layer, int nightLayer)
        {
            EnsureFolders();
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.TrafficModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            foreach (MeshFilter f in AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.CityModel).GetComponentsInChildren<MeshFilter>())
                if (f.name.StartsWith("Npc_Bus")) kit[f.name] = f;
            var result = new List<GameObject>(BuildRealCars(layer, nightLayer));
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

                Physics(root, 7500f, new Vector3(0f, spec.height * 0.5f + 0.02f, 0f), new Vector3(spec.width * 1.96f, spec.height - 0.06f, spec.half * 2f));

                var car = root.AddComponent<NpcCar>();
                car.halfLength = spec.half;
                car.wheelRadius = spec.radius;
                car.wheels = wheels;
                car.body = body.GetComponent<Renderer>();
                car.tailOn = ArtPipeline.Material("NpcTaillightOn");

                GameObject beam = LampKit.Beam(root.transform, new Vector2(10f, 20f), ArtPipeline.Material("HeadBeam")).gameObject;
                beam.transform.localPosition = new Vector3(0f, 0.14f, spec.half + 9.8f);

                // two round lenses in a dark housing on each side instead of a bright rectangle
                var shell = body.GetComponent<MeshFilter>();
                int headSlot = CarPrefabBuilder.SlotOf(car.body, "NpcHeadlight"), tailSlot = CarPrefabBuilder.SlotOf(car.body, "NpcTaillight");
                Bounds front = LampKit.LampArea(root.transform, shell, headSlot, 1f, 0f);
                Bounds rear = LampKit.LampArea(root.transform, shell, tailSlot, -1f, 0f);
                float lens = Mathf.Min(front.extents.y * 0.80f, front.extents.x * 0.34f);
                Debug.Log($"[TaxiEmpire] {spec.name}: headlamp {front.center} size {front.size}, lens {lens:F3}");
                LampKit.Lamp inner = LampKit.OnBody(root.transform, shell, front.center.x - front.extents.x * 0.58f, front.center.y, 1f);
                LampKit.Lamp outer = LampKit.OnBody(root.transform, shell, front.center.x + front.extents.x * 0.12f, front.center.y, 1f);
                LampKit.Lamp tail = LampKit.OnBody(root.transform, shell, rear.center.x, rear.center.y, -1f);
                float round = Mathf.Min(rear.extents.y * 0.80f, rear.extents.x * 0.34f);
                LampKit.Lamp tailIn = LampKit.OnBody(root.transform, shell, rear.center.x - rear.extents.x * 0.58f, rear.center.y, -1f);
                LampKit.Lamp tailOut = LampKit.OnBody(root.transform, shell, rear.center.x + rear.extents.x * 0.12f, rear.center.y, -1f);
                foreach (float side in new[] { -1f, 1f })
                {
                    Mesh patch = LampKit.Patch($"Signal_{spec.name}_{(side < 0f ? "L" : "R")}", root.transform, shell, side,
                        (headSlot, 1f, front.center.x + front.extents.x * 0.50f), (tailSlot, -1f, rear.center.x + rear.extents.x * 0.50f));
                    GameObject signal = LampKit.Show(side < 0f ? "SignalLeft" : "SignalRight", root.transform, patch, ArtPipeline.Material("CarSignal")).gameObject;
                    signal.SetActive(false);
                    if (side < 0f) car.leftSignal = signal;
                    else car.rightSignal = signal;
                }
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
                if (spec.name == "Npc_Bus")
                {
                    car.bus = root.AddComponent<Bus>();
                    var wreck = root.AddComponent<NpcWreck>();
                    Transform cabin = root.transform.Find("Cabin");
                    (wreck.shell, wreck.glass, wreck.hasDoors) = (body.GetComponent<MeshFilter>(), cabin.GetComponent<MeshFilter>(), false);
                    (wreck.trimSlot, wreck.glassSlot) = (CarPrefabBuilder.SlotOf(body.GetComponent<Renderer>(), "CarTrim"), CarPrefabBuilder.SlotOf(cabin.GetComponent<Renderer>(), "NpcGlass"));
                    car.engine = "bus";
                    GameObject signs = Copy(kit["Npc_Bus_Signs"], "Signs", root.transform);
                    car.bus.signs = signs.GetComponent<MeshFilter>();
                    car.bus.signs.sharedMesh = LampKit.Own("Npc_Bus_Signs", kit["Npc_Bus_Signs"].sharedMesh);
                    car.plates = LampKit.Show("Plates", root.transform, LampKit.Plates("Plates_Npc_Bus", new[] { 0f, -4.326f, 0.56f, 0f, -1f, 0f },
                        new[] { 0f, 4.326f, 0.62f, 0f, 1f, 0f }, 0), ArtPipeline.Material("Plates")).GetComponent<MeshFilter>();
                    // Blender y runs backwards: see DOORS in city_extras.py
                    car.bus.doors = new[] { ("Npc_Bus_DoorF", 3.5f), ("Npc_Bus_DoorR", -0.6f) }.Select(d =>
                    {
                        GameObject door = Copy(kit[d.Item1], d.Item1, root.transform);
                        door.transform.localPosition = new Vector3(1.13f, 0f, d.Item2);
                        return door.transform;
                    }).ToArray();
                }

                foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                beam.layer = car.glare.gameObject.layer = nightLayer;
                result.Add(Save(root));
            }
            return result.ToArray();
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
        public static GameObject Driver(int layer, Material outfit, float belt, float windscreen, float roof, string kind = "Man", int look = 0)
        {
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.PeopleModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            const float scale = 0.9f, hipJoint = 0.93f;
            GameObject person = Person(kit, kind, layer, true, look);
            person.name = "Driver";
            float hipsY = belt - 0.27f, hipsZ = windscreen - 1.19f;
            Vector3 root = new(-0.36f, hipsY - hipJoint * scale, hipsZ);
            person.transform.localPosition = root;
            person.transform.localScale = Vector3.one * scale;
            var animator = person.GetComponent<PersonAnimator>();
            animator.skin.sharedMaterial = outfit;
            animator.ownView = OwnView(animator.near[look]);
            animator.skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var driver = person.AddComponent<CarDriver>();
            driver.wheelCenter = new Vector3(-0.36f, belt + 0.03f, windscreen - 0.615f);
            (driver.floor, driver.reach) = (belt - 0.63f, windscreen - 1f);

            foreach (Transform t in person.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return person;
        }

        /// <summary>Somebody on a bench of a boat, or astride a jet ski with hands that can hold its bar.</summary>
        public static GameObject Sitter(int layer, int k, bool grips = false)
        {
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.PeopleModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            GameObject person = Person(kit, k % 2 == 1 ? "Woman" : "Man", layer, grips, k / 2 % Looks);
            person.name = "Sitter";
            person.GetComponent<PersonAnimator>().startPose = PersonPose.Sit;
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
            // the corners that are not used any more go too: the browser moves every one of them on the processor
            int[] used = kept.Distinct().ToArray();
            var place = new Dictionary<int, int>();
            for (int k = 0; k < used.Length; k++) place[used[k]] = k;
            Vector3[] points = whole.vertices, normals = whole.normals;
            Vector2[] uvs = whole.uv;
            mesh.Clear();
            mesh.SetVertices(used.Select(i => points[i]).ToList());
            mesh.SetNormals(used.Select(i => normals[i]).ToList());
            mesh.SetUVs(0, used.Select(i => uvs[i]).ToList());
            mesh.boneWeights = used.Select(i => weights[i]).ToArray();
            mesh.bindposes = whole.bindposes;
            mesh.SetTriangles(kept.Select(i => place[i]).ToList(), 0);
            mesh.RecalculateBounds();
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
            cabin.transform.Find("SteeringColumn").SetParent(crew, true);
            CarPrefabBuilder.Pedals(crew, cabin.transform.Find("PedalGas"), cabin.transform.Find("PedalBrake"));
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
            ("Hand_L", "LowerArm_L"), ("Hand_R", "LowerArm_R"),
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

        /// <summary>People who only stand about and walk to a bus.</summary>
        public static GameObject[] BuildWaiting(int layer)
        {
            Dictionary<string, MeshFilter> kit = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPipeline.PeopleModel)
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name);
            return new[] { "Man", "Woman" }.Select(kind =>
            {
                GameObject person = Person(kit, kind, layer);
                person.name = "Waiting_" + kind;
                return Save(person);
            }).ToArray();
        }

        /// <summary>Merges the limb meshes into one skinned mesh, each limb bound rigidly to its joint.</summary>
        private const float NeckFrom = 1.445f;
        private const int ChestBone = 1, HeadBone = 2;

        /// <summary>How many different men, and how many women, there are in the kit.</summary>
        public const int Looks = 6;

        /// <summary>A person who can change into every look of their kind; <paramref name="look"/> is the first one.</summary>
        private static GameObject Person(Dictionary<string, MeshFilter> kit, string kind, int layer, bool grips = false, int look = 0)
        {
            var root = new GameObject(kind) { layer = layer };
            var bones = new Dictionary<string, Transform>();
            var bind = new List<Matrix4x4>();
            foreach ((string part, string parent) in Skeleton)
            {
                MeshFilter source = kit[$"{kind}0_{part}"];
                var bone = new GameObject(part) { layer = layer }.transform;
                bone.SetParent(root.transform, false);
                bone.position = (source.transform.root.worldToLocalMatrix * source.transform.localToWorldMatrix).MultiplyPoint3x4(Vector3.zero);
                if (parent != null) bone.SetParent(bones[parent], true);
                bones[part] = bone;
                bind.Add(bone.worldToLocalMatrix * root.transform.localToWorldMatrix);
            }
            Mesh[] near = Enumerable.Range(0, Looks).Select(k => Merge(kit, $"{kind}{k}", grips, false, bind)).ToArray();
            Mesh[] far = Enumerable.Range(0, Looks).Select(k => Merge(kit, $"{kind}{k}", grips, true, bind)).ToArray();

            var skin = new GameObject("Skin") { layer = layer }.AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(root.transform, false);
            skin.sharedMesh = far[look];
            skin.bones = Skeleton.Select(s => bones[s.part]).ToArray();
            skin.rootBone = bones["Pelvis"];
            skin.localBounds = new Bounds(Vector3.zero, new Vector3(1.8f, 2.4f, 1.8f));
            skin.sharedMaterial = ArtPipeline.Material("People_0");
            skin.quality = SkinQuality.Bone1;

            var person = root.AddComponent<PersonAnimator>();
            person.skin = skin;
            (person.near, person.far, person.look) = (near, far, look);
            (person.hips, person.chest, person.head) = (bones["Pelvis"], bones["Chest"], bones["Head"]);
            (person.upperArmL, person.lowerArmL, person.upperArmR, person.lowerArmR) =
                (bones["UpperArm_L"], bones["LowerArm_L"], bones["UpperArm_R"], bones["LowerArm_R"]);
            (person.handL, person.handR) = (bones["Hand_L"], bones["Hand_R"]);
            (person.thighL, person.shinL, person.footL) = (bones["Thigh_L"], bones["Shin_L"], bones["Foot_L"]);
            (person.thighR, person.shinR, person.footR) = (bones["Thigh_R"], bones["Shin_R"], bones["Foot_R"]);
            return root;
        }

        private static readonly HashSet<string> mergedNow = new();

        /// <summary>One skinned mesh of all parts of a look: the full one, or the simple one for further away.</summary>
        private static Mesh Merge(Dictionary<string, MeshFilter> kit, string look, bool grips, bool distant, List<Matrix4x4> bind)
        {
            string name = look + (distant ? "Far" : grips ? "Driver" : ""), path = $"{MeshFolder}/{name}.asset";
            Mesh merged = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (merged != null && mergedNow.Contains(name)) return merged;
            mergedNow.Add(name);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var triangles = new List<int>();
            for (int b = 0; b < Skeleton.Length; b++)
            {
                string part = Skeleton[b].part;
                string piece = distant ? part.Replace("Hand_", "HandFar_").Replace("Head", "HeadFar") : grips ? part.Replace("Hand_", "Grip_") : part;
                MeshFilter source = kit[look + "_" + piece];
                Matrix4x4 toModel = source.transform.root.worldToLocalMatrix * source.transform.localToWorldMatrix;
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
            bool isNew = merged == null;
            if (isNew) merged = new Mesh();
            merged.Clear();
            merged.name = name;
            merged.SetVertices(vertices);
            merged.SetNormals(normals);
            merged.SetUVs(0, uvs);
            merged.boneWeights = weights.ToArray();
            merged.bindposes = bind.ToArray();
            merged.SetTriangles(triangles, 0);
            merged.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(merged, path);
            else EditorUtility.SetDirty(merged);
            return merged;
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
