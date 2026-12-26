using System;
using TaxiEmpire.Core;
using UnityEngine;

namespace TaxiEmpire.City
{
    public enum PlaceKind { Address, Station, Mall, Hotel, Park, Office, Fuel, TaxiRank, Stadium, Camp, Tuning }

    /// <summary>A spot on the road network: T metres after leaving junction (I, J) in direction Dir (0 N, 1 E, 2 S, 3 W).</summary>
    [Serializable]
    public struct RoadPoint
    {
        public int I, J, Dir;
        public float T;

        public RoadPoint(int i, int j, int dir, float t) => (I, J, Dir, T) = (i, j, dir, t);
    }

    [Serializable]
    public struct Place
    {
        public PlaceKind kind;
        public RoadPoint point;
    }

    /// <summary>The way through a filling station for traffic: off the street, past the pumps and back onto the same stretch.</summary>
    [Serializable]
    public sealed class Forecourt
    {
        [Tooltip("The stretch of street in front; T is where cars leave it")]
        public RoadPoint road;
        [Tooltip("Metres from the junction where they are back on it")]
        public float back;
        public Vector3[] path = Array.Empty<Vector3>();
        [Tooltip("Metres along the path to the pump")]
        public float pump;
        [NonSerialized] private float[] along;

        public float Length
        {
            get
            {
                Measure();
                return along[^1];
            }
        }

        private void Measure()
        {
            if (along != null && along.Length == path.Length) return;
            along = new float[path.Length];
            for (int k = 1; k < path.Length; k++) along[k] = along[k - 1] + Vector3.Distance(path[k - 1], path[k]);
        }

        public Vector3 At(float metres, out Vector3 forward)
        {
            Measure();
            int k = Array.BinarySearch(along, metres);
            if (k < 0) k = ~k - 1;
            k = Mathf.Clamp(k, 0, path.Length - 2);
            forward = (path[k + 1] - path[k]).normalized;
            return Vector3.LerpUnclamped(path[k], path[k + 1], (metres - along[k]) / (along[k + 1] - along[k]));
        }
    }

    /// <summary>The street grid: geometry, lanes, named places and addresses.</summary>
    [DefaultExecutionOrder(-90)]
    public sealed class CityMap : MonoBehaviour
    {
        public const float Step = 80f;
        public const float JunctionHalf = 10f;
        public const float StraightLength = Step - 2f * JunctionHalf;
        public const float RoadHalf = 6f;
        public const float WalkHeight = 0.12f;

        public static CityMap Instance { get; private set; }

        /// <summary>The mountain road leaves the grid here, eastwards.</summary>
        public const int SpurI = 13, SpurJ = 9;
        /// <summary>This row of blocks is the river; only the bridges of the kept streets cross it.</summary>
        public const int RiverRow = 5;

        public int nodes = 10;
        [Tooltip("Lines of the grid that carry traffic; the others are walking streets")]
        public int[] columns = Array.Empty<int>(), rows = Array.Empty<int>();
        [Tooltip("Centre line of the mountain road, from its junction to the camp")]
        public Vector3[] spur = Array.Empty<Vector3>();
        public Place[] places = Array.Empty<Place>();
        public Vector3[] lamps = Array.Empty<Vector3>();
        [Tooltip("Where buses stop: the middle of the bus")]
        public RoadPoint[] busStops = Array.Empty<RoadPoint>();
        public Forecourt[] forecourts = Array.Empty<Forecourt>();
        public Texture2D mapTexture;
        [Tooltip("World metres across the map picture, which is centred on the city")]
        public float mapSize = 900f;
        [Tooltip("Part of the texture shown in that square: the texture itself reaches from the city to the mountains")]
        public Rect mapUv = new(0f, 0f, 1f, 1f);
        [Tooltip("World metres the big map shows at first")]
        public float mapView = 900f;

        // Streets along Z (first half), then streets along X: Russian, English, Uzbek.
        private static readonly string[,] Streets =
        {
            { "Садовая", "Garden St", "Bog‘ ko‘chasi" }, { "Мира", "Peace St", "Tinchlik ko‘chasi" },
            { "Шёлкового пути", "Silk Road St", "Ipak yo‘li" }, { "Весенняя", "Spring St", "Bahor ko‘chasi" },
            { "Центральная", "Central Ave", "Markaziy ko‘cha" }, { "Звёздная", "Star St", "Yulduz ko‘chasi" },
            { "Ореховая", "Walnut St", "Yong‘oq ko‘chasi" }, { "Речная", "River St", "Daryo ko‘chasi" },
            { "Гранатовая", "Pomegranate St", "Anor ko‘chasi" }, { "Светлая", "Bright St", "Nurli ko‘cha" },
            { "Лесная", "Forest St", "O‘rmon ko‘chasi" }, { "Солнечная", "Sunny St", "Quyoshli ko‘cha" },
            { "Университетская", "University St", "Universitet ko‘chasi" }, { "Проспект Навои", "Navoi Ave", "Navoiy shohko‘chasi" },

            { "Вокзальная", "Station St", "Vokzal ko‘chasi" }, { "Дружбы", "Friendship St", "Do‘stlik ko‘chasi" },
            { "Мастеров", "Craftsmen St", "Hunarmandlar ko‘chasi" }, { "Чинаровая", "Plane Tree St", "Chinor ko‘chasi" },
            { "Парковая", "Park St", "Istirohat ko‘chasi" }, { "Проспект Столицы", "Capital Ave", "Poytaxt shohko‘chasi" },
            { "Школьная", "School St", "Maktab ko‘chasi" }, { "Абрикосовая", "Apricot St", "O‘rik ko‘chasi" },
            { "Южная", "South St", "Janubiy ko‘cha" }, { "Рассветная", "Dawn St", "Tong ko‘chasi" },
            { "Спортивная", "Sports St", "Sport ko‘chasi" }, { "Хлопковая", "Cotton St", "Paxta ko‘chasi" },
            { "Театральная", "Theatre St", "Teatr ko‘chasi" }, { "Новая", "New St", "Yangi ko‘cha" },
        };

        private Vector3 Origin => new(-Step * (nodes - 1) / 2f, 0f, -Step * (nodes - 1) / 2f);

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static Vector3 Direction(int dir) => (dir & 3) switch
        {
            0 => Vector3.forward, 1 => Vector3.right, 2 => Vector3.back, _ => Vector3.left,
        };

        public static Vector3 RightOf(int dir) => Direction(dir + 1);

        public static (int i, int j) Step1(int i, int j, int dir) => (dir & 3) switch
        {
            0 => (i, j + 1), 1 => (i + 1, j), 2 => (i, j - 1), _ => (i - 1, j),
        };

        public Vector3 Node(int i, int j) => Origin + new Vector3(i * Step, 0f, j * Step);

        public bool HasNode(int i, int j) => i >= 0 && j >= 0 && i < nodes && j < nodes;

        private static bool Kept(int[] lines, int index) => lines.Length == 0 || Array.IndexOf(lines, index) >= 0;

        /// <summary>A street of the grid for cars. The mountain road is not part of it: see <see cref="HasArm"/>.</summary>
        public bool HasRoad(int i, int j, int dir)
        {
            (int a, int b) = Step1(i, j, dir);
            return HasNode(i, j) && HasNode(a, b) && ((dir & 1) == 0 ? Kept(columns, i) : Kept(rows, j));
        }

        /// <summary>A way for people: a street or a walking street, but not across the open river.</summary>
        public bool HasWay(int i, int j, int dir)
        {
            (int a, int b) = Step1(i, j, dir);
            if (!HasNode(i, j) || !HasNode(a, b)) return false;
            return (dir & 1) != 0 || Mathf.Min(j, b) != RiverRow || Kept(columns, i);
        }

        /// <summary>Does a carriageway leave this junction in that direction, the mountain road included?</summary>
        public bool HasArm(int i, int j, int dir) => HasRoad(i, j, dir) || (i == SpurI && j == SpurJ && (dir & 3) == 1 && HasSpur);

        public int Arms(int i, int j)
        {
            int n = 0;
            for (int d = 0; d < 4; d++)
                if (HasArm(i, j, d)) n++;
            return n;
        }

        public bool HasSignals(int i, int j) => HasNode(i, j) && Arms(i, j) >= 3;

        /// <summary>World position of a road point, shifted to the right of the centre line.</summary>
        public Vector3 Position(in RoadPoint p, float right = 4.6f)
        {
            if (!OnSpur(p)) return Node(p.I, p.J) + Direction(p.Dir) * p.T + RightOf(p.Dir) * right;
            Vector3 at = SpurAt(p.Dir == 1 ? p.T : SpurLength - p.T, out _);
            return at + Vector3.Cross(Vector3.up, Heading(p)).normalized * right;
        }

        /// <summary>A smooth lane for traffic: on the mountain road the direction is averaged, so that the line has no steps.</summary>
        public Vector3 Lane(in RoadPoint p, float right, out Vector3 along)
        {
            if (!OnSpur(p))
            {
                along = Direction(p.Dir);
                return Node(p.I, p.J) + along * p.T + RightOf(p.Dir) * right;
            }
            float metres = p.Dir == 1 ? p.T : SpurLength - p.T;
            Vector3 way = SpurAt(Mathf.Min(SpurLength, metres + 3.5f), out _) - SpurAt(Mathf.Max(0f, metres - 3.5f), out _);
            along = (p.Dir == 1 ? way : -way).normalized;
            return SpurAt(metres, out _) + Vector3.Cross(Vector3.up, along).normalized * right;
        }

        /// <summary>The way a car drives at a road point.</summary>
        public Vector3 Heading(in RoadPoint p)
        {
            if (!OnSpur(p)) return Direction(p.Dir);
            SpurAt(p.Dir == 1 ? p.T : SpurLength - p.T, out Vector3 along);
            return p.Dir == 1 ? along : -along;
        }

        /// <summary>Metres from the junction a road point is counted from to the next one.</summary>
        public float StretchLength(in RoadPoint p) => OnSpur(p) ? SpurLength : Step;

        // ------------------------------------------------------------ the mountain road
        private float[] spurDistance;

        public bool HasSpur => spur.Length > 1;

        /// <summary>Uphill points are counted from the junction in direction 1; downhill ones from the far end, as if a junction stood there.</summary>
        public bool OnSpur(in RoadPoint p) => HasSpur && p.J == SpurJ && ((p.I == SpurI && p.Dir == 1) || (p.I == SpurI + 1 && p.Dir == 3));

        public float SpurLength
        {
            get
            {
                Measure();
                return spurDistance[^1];
            }
        }

        private void Measure()
        {
            if (spurDistance != null && spurDistance.Length == spur.Length) return;
            spurDistance = new float[spur.Length];
            for (int k = 1; k < spur.Length; k++) spurDistance[k] = spurDistance[k - 1] + Vector3.Distance(spur[k - 1], spur[k]);
        }

        /// <summary>A point of the centre line that many metres from the junction, and the uphill direction there.</summary>
        public Vector3 SpurAt(float metres, out Vector3 along)
        {
            Measure();
            int k = Array.BinarySearch(spurDistance, metres);
            if (k < 0) k = ~k - 1;
            k = Mathf.Clamp(k, 0, spur.Length - 2);
            along = (spur[k + 1] - spur[k]).normalized;
            return Vector3.Lerp(spur[k], spur[k + 1], (metres - spurDistance[k]) / (spurDistance[k + 1] - spurDistance[k]));
        }

        /// <summary>The nearest point of the mountain road: metres from the junction, and how far away it is on the map.</summary>
        public float NearestSpur(Vector3 position, out float distance)
        {
            Measure();
            float best = float.MaxValue, metres = 0f;
            var p = new Vector2(position.x, position.z);
            for (int k = 0; k + 1 < spur.Length; k++)
            {
                var a = new Vector2(spur[k].x, spur[k].z);
                Vector2 step = new Vector2(spur[k + 1].x, spur[k + 1].z) - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, step) / step.sqrMagnitude), d = (p - a - step * t).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                metres = Mathf.Lerp(spurDistance[k], spurDistance[k + 1], t);
            }
            distance = Mathf.Sqrt(best);
            return metres;
        }

        /// <summary>Is this place outside the grid, on the side of the mountains?</summary>
        public bool InMountains(Vector3 position) => HasSpur && position.x > Node(SpurI, SpurJ).x + JunctionHalf
            && (position.x > Node(SpurI, SpurJ).x + 72f || Mathf.Abs(position.z - Node(SpurI, SpurJ).z) < JunctionHalf);

        /// <summary>Is this spot on asphalt where cars drive?</summary>
        public bool OnCarriageway(Vector3 position)
        {
            if (InMountains(position))
            {
                NearestSpur(position, out float away);
                return away < RoadHalf;
            }
            (int i, int j) = NearestNode(position);
            Vector3 d = position - Node(i, j);
            float x = Mathf.Abs(d.x), z = Mathf.Abs(d.z);
            if (x < RoadHalf && z < RoadHalf) return Arms(i, j) > 0;
            return (x < RoadHalf && HasArm(i, j, d.z >= 0f ? 0 : 2)) || (z < RoadHalf && HasArm(i, j, d.x >= 0f ? 1 : 3));
        }

        /// <summary>Height a person stands at: asphalt, pavement or the mountain road.</summary>
        public float GroundHeight(Vector3 position)
        {
            if (InMountains(position)) return SpurAt(NearestSpur(position, out _), out _).y;
            return OnCarriageway(position) ? 0f : WalkHeight;
        }

        /// <summary>The nearest line that carries traffic.</summary>
        private int NearestLine(int[] lines, float at)
        {
            if (lines.Length == 0) return Mathf.Clamp(Mathf.RoundToInt(at), 0, nodes - 1);
            int best = lines[0];
            foreach (int line in lines)
                if (Mathf.Abs(line - at) < Mathf.Abs(best - at)) best = line;
            return best;
        }

        /// <summary>The junction closest to a position.</summary>
        public (int i, int j) NearestNode(Vector3 position)
        {
            Vector3 g = (position - Origin) / Step;
            return (Mathf.Clamp(Mathf.RoundToInt(g.x), 0, nodes - 1), Mathf.Clamp(Mathf.RoundToInt(g.z), 0, nodes - 1));
        }

        /// <summary>Projects a position onto the nearest street, as seen by someone heading along <paramref name="heading"/>.</summary>
        public RoadPoint Project(Vector3 position, Vector3 heading)
        {
            if (InMountains(position))
            {
                float metres = NearestSpur(position, out _);
                SpurAt(metres, out Vector3 along);
                return Vector3.Dot(heading, along) >= 0f ? new RoadPoint(SpurI, SpurJ, 1, metres) : new RoadPoint(SpurI + 1, SpurJ, 3, SpurLength - metres);
            }
            Vector3 g = (position - Origin) / Step;
            int ni = NearestLine(columns, g.x), nj = NearestLine(rows, g.z);
            float offX = Mathf.Abs(g.x - ni), offZ = Mathf.Abs(g.z - nj);
            bool alongZ = Mathf.Abs(offX - offZ) < 0.12f ? Mathf.Abs(heading.z) >= Mathf.Abs(heading.x) : offX < offZ;
            if (alongZ)
            {
                int j0 = Mathf.Clamp(Mathf.FloorToInt(g.z), 0, nodes - 2);
                float t = Mathf.Clamp01(g.z - j0) * Step;
                return heading.z >= 0f ? new RoadPoint(ni, j0, 0, t) : new RoadPoint(ni, j0 + 1, 2, Step - t);
            }
            int i0 = Mathf.Clamp(Mathf.FloorToInt(g.x), 0, nodes - 2);
            float s = Mathf.Clamp01(g.x - i0) * Step;
            return heading.x >= 0f ? new RoadPoint(i0, nj, 1, s) : new RoadPoint(i0 + 1, nj, 3, Step - s);
        }

        public string Street(in RoadPoint p)
        {
            if (OnSpur(p)) return Localization.Get("street.mountain");
            bool alongZ = (p.Dir & 1) == 0;
            return StreetName(alongZ, alongZ ? p.I : p.J);
        }

        /// <summary>Name of the street that runs along Z at column <paramref name="index"/>, or along X at that row.</summary>
        public static string StreetName(bool alongZ, int index)
        {
            int half = Streets.GetLength(0) / 2;
            int row = alongZ ? index % half : half + index % half;
            return Streets[row, (int)GameSettings.Language];
        }

        /// <summary>"Named place" or "Street, house".</summary>
        public string Address(in RoadPoint p)
        {
            foreach (Place place in places)
                if (place.kind is not (PlaceKind.Address or PlaceKind.TaxiRank) && place.point.I == p.I && place.point.J == p.J
                    && place.point.Dir == p.Dir && Mathf.Abs(place.point.T - p.T) < 1f)
                    return Localization.Get("place." + place.kind.ToString().ToLowerInvariant()) + ", " + Street(p);

            if (OnSpur(p)) return Street(p) + ", " + Mathf.Max(1, Mathf.RoundToInt((p.Dir == 1 ? p.T : SpurLength - p.T) / 25f));
            Vector3 w = Position(p, 0f) - Origin;
            float along = (p.Dir & 1) == 0 ? w.z : w.x;
            int house = Mathf.Max(1, Mathf.FloorToInt(along / 14f) * 2 + (p.Dir < 2 ? 2 : 1));
            return Street(p) + ", " + house;
        }
    }
}
