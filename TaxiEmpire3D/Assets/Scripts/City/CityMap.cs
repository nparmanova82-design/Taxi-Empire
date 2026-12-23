using System;
using TaxiEmpire.Core;
using UnityEngine;

namespace TaxiEmpire.City
{
    public enum PlaceKind { Address, Station, Mall, Hotel, Park, Office, Fuel, TaxiRank, Stadium }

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

        public int nodes = 10;
        public Place[] places = Array.Empty<Place>();
        public Vector3[] lamps = Array.Empty<Vector3>();
        public Texture2D mapTexture;
        [Tooltip("World metres covered by the map texture")]
        public float mapSize = 900f;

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

        public bool HasRoad(int i, int j, int dir)
        {
            (int a, int b) = Step1(i, j, dir);
            return HasNode(i, j) && HasNode(a, b);
        }

        public int Arms(int i, int j)
        {
            int n = 0;
            for (int d = 0; d < 4; d++)
                if (HasRoad(i, j, d)) n++;
            return n;
        }

        public bool HasSignals(int i, int j) => HasNode(i, j) && Arms(i, j) >= 3;

        /// <summary>World position of a road point, shifted to the right of the centre line.</summary>
        public Vector3 Position(in RoadPoint p, float right = 4.6f) =>
            Node(p.I, p.J) + Direction(p.Dir) * p.T + RightOf(p.Dir) * right;

        /// <summary>The junction closest to a position.</summary>
        public (int i, int j) NearestNode(Vector3 position)
        {
            Vector3 g = (position - Origin) / Step;
            return (Mathf.Clamp(Mathf.RoundToInt(g.x), 0, nodes - 1), Mathf.Clamp(Mathf.RoundToInt(g.z), 0, nodes - 1));
        }

        /// <summary>Projects a position onto the nearest street, as seen by someone heading along <paramref name="heading"/>.</summary>
        public RoadPoint Project(Vector3 position, Vector3 heading)
        {
            Vector3 g = (position - Origin) / Step;
            int ni = Mathf.Clamp(Mathf.RoundToInt(g.x), 0, nodes - 1), nj = Mathf.Clamp(Mathf.RoundToInt(g.z), 0, nodes - 1);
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

            Vector3 w = Position(p, 0f) - Origin;
            float along = (p.Dir & 1) == 0 ? w.z : w.x;
            int house = Mathf.Max(1, Mathf.FloorToInt(along / 14f) * 2 + (p.Dir < 2 ? 2 : 1));
            return Street(p) + ", " + house;
        }
    }
}
