"""The street grid of City_Capital, the same numbers as CityMap.cs, and the order rules of EconomyConfig."""
import json
import math
import os
import random
from dataclasses import dataclass

HERE = os.path.dirname(os.path.abspath(__file__))
STEP = 80.0


@dataclass(frozen=True)
class RoadPoint:
    """T metres after leaving junction (i, j) in direction dir: 0 north (+z), 1 east (+x), 2 south, 3 west."""
    i: int
    j: int
    dir: int
    t: float

    def as_list(self):
        return [self.i, self.j, self.dir, round(self.t, 2)]


@dataclass(frozen=True)
class Tariff:
    cls: str
    base: float
    per_km: float
    weight: float
    pace_kmh: float
    needs: int   # lowest car class index that may take it


# same numbers as EconomyConfig.tariffs; "needs" is the lowest car rank (VehicleDefinition.Rank) the client rides in
TARIFFS = [
    # the same numbers as EconomyConfig.cs in the game (0.8: comfort+ between comfort and business)
    Tariff("Economy", 15, 42, 5, 16, 0),
    Tariff("Station", 22, 50, 2, 17, 0),
    Tariff("Urgent", 30, 75, 2, 25, 0),
    Tariff("Comfort", 30, 68, 3, 17, 1),
    Tariff("ComfortPlus", 42, 85, 3, 17.5, 2),
    Tariff("Business", 55, 105, 3, 18, 3),
    Tariff("Vip", 100, 175, 3, 19, 4),
]
BEST_TIP, XP_PER_ORDER, XP_PER_KM, XP_LEVEL_BASE = 0.25, 20, 18.0, 60
DIRECTIONS = [(0, 1), (1, 0), (0, -1), (-1, 0)]


def tariff_allowed(tariff: Tariff, car_rank: int) -> bool:
    return car_rank >= tariff.needs


class City:
    def __init__(self, path=os.path.join(HERE, "city.json")):
        data = {}
        if os.path.exists(path):
            with open(path, encoding="utf-8") as f:
                data = json.load(f)
        self.nodes = int(data.get("nodes", 10))
        # lines of the grid with traffic (0.10); an old file without them means every street
        self.columns = set(data.get("columns", range(self.nodes)))
        self.rows = set(data.get("rows", range(self.nodes)))
        self.places = [(p["kind"], RoadPoint(*p["point"])) for p in data.get("places", [])]
        self.car_ranks = {c["id"]: int(c.get("rank", 0)) for c in data.get("cars", [])}
        self.car_speed = {c["id"]: float(c["maxSpeedKmh"]) for c in data.get("cars", [])}
        self.origin = -STEP * (self.nodes - 1) / 2

    # ------------------------------------------------------------ geometry
    def node(self, i, j):
        return (self.origin + i * STEP, self.origin + j * STEP)

    def has_road(self, i, j, d):
        dx, dz = DIRECTIONS[d & 3]
        if (i if d & 1 == 0 else j) not in (self.columns if d & 1 == 0 else self.rows):
            return False
        return 0 <= i < self.nodes and 0 <= j < self.nodes and 0 <= i + dx < self.nodes and 0 <= j + dz < self.nodes

    def position(self, p: RoadPoint, right=4.6):
        """World x, z of a road point, shifted to the right of the centre line like CityMap.Position."""
        x, z = self.node(p.i, p.j)
        fx, fz = DIRECTIONS[p.dir & 3]
        rx, rz = DIRECTIONS[(p.dir + 1) & 3]
        return (x + fx * p.t + rx * right, z + fz * p.t + rz * right)

    def nearest_node(self, x, z):
        clamp = lambda v: max(0, min(self.nodes - 1, round(v)))
        return clamp((x - self.origin) / STEP), clamp((z - self.origin) / STEP)

    def distance(self, a: RoadPoint, b: RoadPoint) -> float:
        """Driving metres along the grid; a turn back costs a block, like the planner avoids U-turns."""
        ax, az = self.position(a, 0)
        bx, bz = self.position(b, 0)
        metres = abs(ax - bx) + abs(az - bz)
        fx, fz = DIRECTIONS[a.dir & 3]
        if (bx - ax) * fx + (bz - az) * fz < -1:   # the goal is behind: go round a block
            metres += STEP
        return metres

    # ------------------------------------------------------------ orders
    def random_point(self, rng: random.Random, near=None) -> RoadPoint:
        if self.places and rng.random() < 0.4:
            return rng.choice(self.places)[1]
        for _ in range(40):
            if near:
                ci, cj = near
                i, j = ci + rng.randint(-3, 3), cj + rng.randint(-3, 3)
            else:
                i, j = rng.randrange(self.nodes), rng.randrange(self.nodes)
            d = rng.randrange(4)
            if self.has_road(i, j, d):
                return RoadPoint(i, j, d, float(rng.randint(26, 55)))
        return RoadPoint(0, 0, 0, 40.0)

    def station(self):
        for kind, point in self.places:
            if kind == "Station":
                return point
        return None


def fare_for(tariff: Tariff, trip_m: float, rng: random.Random) -> int:
    # the map is compact, so one map kilometre is billed as three (as in TaxiOrderManager)
    return round(tariff.base + tariff.per_km * trip_m / 1000 * 3 * (0.92 + 0.2 * rng.random()))


def tip_for(fare: int, stars: float) -> int:
    k = min(1.0, max(0.0, (stars - 3.5) / 1.5))
    return round(fare * BEST_TIP * k)


def xp_for(trip_m: float, stars: float) -> int:
    return round((XP_PER_ORDER + XP_PER_KM * trip_m / 1000) * stars / 5)


def pick_tariff(rng: random.Random, car_rank: int = 99) -> Tariff:
    """A client class by weight, among those the given car may carry."""
    fit = [t for t in TARIFFS if t.needs <= car_rank] or TARIFFS[:1]
    roll = rng.random() * sum(t.weight for t in fit)
    for t in fit:
        roll -= t.weight
        if roll <= 0:
            return t
    return fit[0]


def flat_distance(a, b):
    return math.hypot(a[0] - b[0], a[1] - b[1])
