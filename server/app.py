"""Taxi Empire 3D game server: accounts, cloud careers and the shared city where drivers race for the same clients.

HTTP (JSON):  POST /api/register, POST /api/login, POST /api/logout, GET /api/me, PUT /api/career, GET /api/top, GET /health
WebSocket:    GET /ws  — first message {"t": "auth", "token": ..., "car": ...}
"""
import asyncio
import json
import logging
import os
import random
import re
import time
import uuid

from aiohttp import WSMsgType, web

import city as citymod
from db import Database

log = logging.getLogger("taxi")

NAME_RE = re.compile(r"^[0-9A-Za-zА-Яа-яЁёЎўҚқҒғҲҳʻʼ‘’'_\-. ]{3,16}$")
ROOM_SIZE = 10
TICK = 0.1                 # seconds between car snapshots
PICKUP_RADIUS = 16.0       # metres; the game asks for 11
STOPPED_KMH = 8.0
MAX_CAREER_BYTES = 16384
# push-to-talk: a quarter second of 8 kHz mu-law is 2000 bytes, 2668 in base64
MAX_VOICE_CHUNK, MAX_VOICE_PER_SECOND = 3600, 16000


class Limiter:
    """At most `count` tries per key in `seconds`, for logins and registrations."""

    def __init__(self, count=20, seconds=600):
        self.count, self.seconds, self.seen = count, seconds, {}

    def allow(self, key: str) -> bool:
        now = time.monotonic()
        hits = [t for t in self.seen.get(key, []) if now - t < self.seconds]
        if len(hits) >= self.count:
            self.seen[key] = hits
            return False
        hits.append(now)
        self.seen[key] = hits
        if len(self.seen) > 5000:
            self.seen = {k: v for k, v in self.seen.items() if v and now - v[-1] < self.seconds}
        return True


class Order:
    def __init__(self, tariff, frm, to, trip_m, fare, expires):
        self.id = uuid.uuid4().hex[:12]
        self.tariff, self.frm, self.to, self.trip_m, self.fare, self.expires = tariff, frm, to, trip_m, fare, expires
        self.taken_by = None
        self.picked_at = 0.0

    def as_offer(self):
        return {"id": self.id, "cls": self.tariff.cls, "from": self.frm.as_list(), "to": self.to.as_list(),
                "trip": round(self.trip_m), "fare": self.fare, "left": round(max(0.0, self.expires - time.monotonic()))}


class Driver:
    def __init__(self, player_id, name, ws, car, level):
        self.id, self.name, self.ws, self.car, self.level = player_id, name, ws, car, level
        self.x = self.z = self.y = self.yaw = self.speed = 0.0
        self.lights = 0
        self.placed = False
        self.last_state = 0.0
        self.order = None
        self.voice_bytes = 0
        self.voice_window = 0.0

    async def send(self, message: dict):
        if not self.ws.closed:
            try:
                await self.ws.send_str(json.dumps(message, ensure_ascii=False, separators=(",", ":")))
            except (ConnectionResetError, RuntimeError):
                pass


class Room:
    def __init__(self, server, number):
        self.server, self.number = server, number
        self.drivers = {}
        self.orders = {}
        self.rng = random.Random()
        self.task = None
        self.next_offer = 0.0

    @property
    def city(self):
        return self.server.city

    # ------------------------------------------------------------ people
    async def join(self, driver: Driver):
        self.drivers[driver.id] = driver
        if self.task is None:
            self.task = asyncio.create_task(self.run())
        await driver.send({"t": "welcome", "pid": driver.id, "room": self.number,
                           "drivers": [{"pid": d.id, "name": d.name, "car": d.car} for d in self.drivers.values() if d.id != driver.id],
                           "offers": [o.as_offer() for o in self.orders.values() if o.taken_by is None],
                           "top": await self.server.db.top()})
        await self.broadcast({"t": "join", "pid": driver.id, "name": driver.name, "car": driver.car}, skip=driver.id)

    async def leave(self, driver: Driver):
        if self.drivers.get(driver.id) is not driver:
            return
        del self.drivers[driver.id]
        for order in [o for o in self.orders.values() if o.taken_by == driver.id]:
            del self.orders[order.id]
        await self.broadcast({"t": "leave", "pid": driver.id})

    async def broadcast(self, message: dict, skip=None):
        text = json.dumps(message, ensure_ascii=False, separators=(",", ":"))
        for d in list(self.drivers.values()):
            if d.id != skip and not d.ws.closed:
                try:
                    await d.ws.send_str(text)
                except (ConnectionResetError, RuntimeError):
                    pass

    # ------------------------------------------------------------ the loop
    async def run(self):
        try:
            while self.drivers:
                await asyncio.sleep(TICK)
                cars = [{"pid": d.id, "car": d.car, "x": round(d.x, 2), "y": round(d.y, 2), "z": round(d.z, 2),
                         "r": round(d.yaw, 1), "v": round(d.speed, 1), "l": d.lights}
                        for d in self.drivers.values() if d.placed]
                if len(cars) > 1 or (cars and len(self.drivers) > 1):
                    await self.broadcast({"t": "cars", "cars": cars})
                await self.tend_offers()
        finally:
            self.task = None
            self.server.forget(self)

    def wanted_offers(self):
        return min(12, 3 + 2 * len(self.drivers))

    async def tend_offers(self):
        now = time.monotonic()
        changed = False
        for order in list(self.orders.values()):
            late = order.taken_by is not None and now > order.picked_at + order.trip_m / 3.0 + 240
            if (order.taken_by is None and now > order.expires) or late:
                del self.orders[order.id]
                changed = order.taken_by is None or changed
        open_count = sum(1 for o in self.orders.values() if o.taken_by is None)
        if open_count < self.wanted_offers() and now >= self.next_offer:
            self.next_offer = now + (0.2 if open_count < 2 else 4.0)
            order = self.make_order(now)
            if order:
                self.orders[order.id] = order
                changed = True
        if changed:
            await self.broadcast({"t": "offers", "offers": [o.as_offer() for o in self.orders.values() if o.taken_by is None]})

    def make_order(self, now):
        placed = [d for d in self.drivers.values() if d.placed]
        if not placed:
            return None
        city = self.city
        for _ in range(30):
            # each client appears near one of the drivers and fits that driver's car
            near = self.rng.choice(placed)
            tariff = citymod.pick_tariff(self.rng, self.city.car_ranks.get(near.car, 0))
            frm = city.random_point(self.rng, near=city.nearest_node(near.x, near.z))
            to = city.random_point(self.rng)
            if tariff.cls == "Station":
                station = city.station()
                if station is None:
                    continue
                if self.rng.random() < 0.5:
                    frm = station
                else:
                    to = station
            trip = city.distance(frm, to)
            if trip < 260 or trip > 1500 or frm == to:
                continue
            # long enough to drive there: the order stays on the board until someone picks the client up
            return Order(tariff, frm, to, trip, citymod.fare_for(tariff, trip, self.rng), now + self.rng.uniform(150, 240))
        return None

    # ------------------------------------------------------------ what drivers say
    async def on_state(self, d: Driver, m: dict):
        try:
            x, y, z = (float(v) for v in m["p"])
            yaw, speed = float(m.get("r", 0)), float(m.get("v", 0))
        except (KeyError, TypeError, ValueError):
            return
        now = time.monotonic()
        if d.placed:
            # a car cannot jump: a position too far from the last one is ignored (it stops teleport cheats)
            limit = 30.0 + (now - d.last_state) * self.server.max_speed
            if citymod.flat_distance((x, z), (d.x, d.z)) > limit and not m.get("reset"):
                return
        d.x, d.y, d.z, d.yaw, d.speed = x, y, z, yaw, max(0.0, min(400.0, speed))
        d.lights = int(m.get("l", 0)) & 0xFF
        car = str(m.get("car", d.car))[:32]
        if car != d.car:
            d.car = car
            await self.broadcast({"t": "join", "pid": d.id, "name": d.name, "car": car}, skip=d.id)
        d.placed, d.last_state = True, now

    async def on_pickup(self, d: Driver, m: dict):
        order = self.orders.get(str(m.get("id")))
        reason = None
        if order is None:
            reason = "gone"
        elif order.taken_by is not None:
            reason = "taken"
        elif d.order is not None:
            reason = "busy"
        elif not citymod.tariff_allowed(order.tariff, self.city.car_ranks.get(d.car, 0)):
            reason = "class"
        elif citymod.flat_distance((d.x, d.z), self.city.position(order.frm)) > PICKUP_RADIUS or d.speed > STOPPED_KMH:
            reason = "far"
        if reason:
            await d.send({"t": "pickup_no", "id": m.get("id"), "why": reason})
            return
        order.taken_by, order.picked_at, d.order = d.id, time.monotonic(), order.id
        await d.send({"t": "pickup_ok", "id": order.id})
        await self.broadcast({"t": "taken", "id": order.id, "by": d.name}, skip=d.id)

    async def on_deliver(self, d: Driver, m: dict):
        order = self.orders.get(str(m.get("id")))
        reason = None
        if order is None or order.taken_by != d.id:
            reason = "gone"
        elif citymod.flat_distance((d.x, d.z), self.city.position(order.to)) > PICKUP_RADIUS or d.speed > STOPPED_KMH:
            reason = "far"
        elif time.monotonic() - order.picked_at < max(4.0, order.trip_m / self.server.max_speed):
            reason = "fast"
        if reason:
            await d.send({"t": "deliver_no", "id": m.get("id"), "why": reason})
            return
        try:
            stars = max(1.0, min(5.0, float(m.get("stars", 5))))
        except (TypeError, ValueError):
            stars = 5.0
        tip = citymod.tip_for(order.fare, stars)
        del self.orders[order.id]
        d.order = None
        if not await self.server.db.pay(order.id, d.id, order.fare + tip):
            await d.send({"t": "deliver_no", "id": order.id, "why": "paid"})
            return
        stats = await self.server.db.stats(d.id)
        await d.send({"t": "paid", "id": order.id, "fare": order.fare, "tip": tip, "xp": citymod.xp_for(order.trip_m, stars),
                      "trip": round(order.trip_m), "earned": stats["earned"], "orders": stats["orders"]})
        await self.broadcast({"t": "top", "top": await self.server.db.top()})

    async def on_voice(self, d: Driver, m: dict):
        """Push-to-talk: a quarter second of 8 kHz mu-law speech for every other driver in the room."""
        data = m.get("d", "")
        if not isinstance(data, str) or len(data) > MAX_VOICE_CHUNK:
            return
        now = time.monotonic()
        if now - d.voice_window > 1.0:
            d.voice_window, d.voice_bytes = now, 0
        d.voice_bytes += len(data)
        if d.voice_bytes > MAX_VOICE_PER_SECOND:
            return
        await self.broadcast({"t": "voice", "pid": d.id, "name": d.name, "d": data, "end": bool(m.get("end", False))}, skip=d.id)

    async def on_cancel(self, d: Driver, m: dict):
        order = self.orders.get(str(m.get("id")))
        if order is not None and order.taken_by == d.id:
            del self.orders[order.id]
        if d.order == str(m.get("id")):
            d.order = None



class Server:
    def __init__(self, db: Database, city: citymod.City, max_speed=75.0):
        self.db, self.city, self.max_speed = db, city, max_speed   # max_speed in m/s, above any car in the game
        self.rooms = []
        self.limiter = Limiter()
        self.online = {}           # player id -> Driver, one connection per account

    def room_for(self) -> Room:
        for room in self.rooms:
            if len(room.drivers) < ROOM_SIZE:
                return room
        room = Room(self, len(self.rooms) + 1)
        self.rooms.append(room)
        return room

    def forget(self, room: Room):
        if not room.drivers and room in self.rooms:
            self.rooms.remove(room)


# ------------------------------------------------------------ HTTP
def client_ip(request) -> str:
    forwarded = request.headers.get("X-Forwarded-For", "")
    return forwarded.split(",")[0].strip() or (request.remote or "?")


def bearer(request) -> str:
    value = request.headers.get("Authorization", "")
    return value[7:].strip() if value.startswith("Bearer ") else ""


async def read_json(request) -> dict:
    if request.content_length and request.content_length > MAX_CAREER_BYTES * 2:
        raise web.HTTPRequestEntityTooLarge(max_size=MAX_CAREER_BYTES * 2, actual_size=request.content_length)
    try:
        data = await request.json()
    except (json.JSONDecodeError, UnicodeDecodeError):
        raise web.HTTPBadRequest(text='{"error":"json"}', content_type="application/json")
    if not isinstance(data, dict):
        raise web.HTTPBadRequest(text='{"error":"json"}', content_type="application/json")
    return data


def error(status: int, code: str):
    return web.json_response({"error": code}, status=status)


@web.middleware
async def cors(request, handler):
    # tokens travel in a header, never in cookies, so any page may call the API
    if request.method == "OPTIONS":
        response = web.Response()
    else:
        try:
            response = await handler(request)
        except web.HTTPException as e:
            response = e
    response.headers["Access-Control-Allow-Origin"] = "*"
    response.headers["Access-Control-Allow-Headers"] = "Authorization, Content-Type"
    response.headers["Access-Control-Allow-Methods"] = "GET, POST, PUT, OPTIONS"
    response.headers["Access-Control-Max-Age"] = "86400"
    return response


async def credentials(request, server: Server):
    if not server.limiter.allow(client_ip(request)):
        return None, None, error(429, "slow_down")
    data = await read_json(request)
    name, password = " ".join(str(data.get("name", "")).split()), str(data.get("password", ""))
    if not NAME_RE.match(name):
        return None, None, error(400, "bad_name")
    if not 6 <= len(password) <= 72:
        return None, None, error(400, "bad_password")
    return name, password, None


async def register(request):
    server = request.app["server"]
    name, password, problem = await credentials(request, server)
    if problem:
        return problem
    made = await server.db.register(name, password)
    if made is None:
        return error(409, "name_taken")
    return web.json_response({"token": made[1], "name": name})


async def login(request):
    server = request.app["server"]
    name, password, problem = await credentials(request, server)
    if problem:
        return problem
    found = await server.db.login(name, password)
    if found is None:
        return error(401, "wrong_login")
    return web.json_response({"token": found[2], "name": found[1]})


async def logout(request):
    await request.app["server"].db.logout(bearer(request))
    return web.json_response({"ok": True})


async def who(request):
    player = await request.app["server"].db.player_for(bearer(request))
    if player is None:
        raise web.HTTPUnauthorized(text='{"error":"login"}', content_type="application/json")
    return player


async def me(request):
    db = request.app["server"].db
    player_id, name = await who(request)
    career, stats = await db.career(player_id), await db.stats(player_id)
    return web.json_response({"name": name, "has_career": career is not None, "career": career, **stats})


async def save_career(request):
    db = request.app["server"].db
    player_id, _ = await who(request)
    data = (await read_json(request)).get("data")
    if not isinstance(data, dict) or len(json.dumps(data)) > MAX_CAREER_BYTES:
        return error(400, "bad_career")
    await db.save_career(player_id, data)
    return web.json_response({"ok": True})


async def top(request):
    return web.json_response({"top": await request.app["server"].db.top(20)})


async def health(request):
    return web.Response(text="ok")


# ------------------------------------------------------------ WebSocket
async def play(request):
    server: Server = request.app["server"]
    ws = web.WebSocketResponse(heartbeat=25, max_msg_size=8192)
    await ws.prepare(request)
    driver = room = None
    try:
        first = await ws.receive(timeout=15)
        if first.type != WSMsgType.TEXT:
            return ws
        hello = json.loads(first.data)
        player = await server.db.player_for(str(hello.get("token", "")))
        if hello.get("t") != "auth" or player is None:
            await ws.send_str('{"t":"error","why":"login"}')
            return ws
        old = server.online.get(player[0])
        if old is not None:
            await old.send({"t": "error", "why": "elsewhere"})
            await old.ws.close()
        driver = Driver(player[0], player[1], ws, str(hello.get("car", "matiz"))[:32], int(hello.get("level", 1) or 1))
        server.online[driver.id] = driver
        room = server.room_for()
        await room.join(driver)
        handlers = {"state": room.on_state, "pickup": room.on_pickup, "deliver": room.on_deliver, "cancel": room.on_cancel,
                    "voice": room.on_voice}
        async for msg in ws:
            if msg.type != WSMsgType.TEXT:
                continue
            try:
                m = json.loads(msg.data)
            except json.JSONDecodeError:
                continue
            handler = handlers.get(m.get("t")) if isinstance(m, dict) else None
            if handler:
                await handler(driver, m)
    except (asyncio.TimeoutError, json.JSONDecodeError, ConnectionResetError):
        pass
    finally:
        if driver is not None:
            if server.online.get(driver.id) is driver:
                del server.online[driver.id]
            if room is not None:
                await room.leave(driver)
    return ws


def create_app(db: Database, city=None, max_speed=75.0) -> web.Application:
    app = web.Application(middlewares=[cors], client_max_size=MAX_CAREER_BYTES * 2)
    app["server"] = Server(db, city or citymod.City(), max_speed)
    app.router.add_get("/health", health)
    app.router.add_post("/api/register", register)
    app.router.add_post("/api/login", login)
    app.router.add_post("/api/logout", logout)
    app.router.add_get("/api/me", me)
    app.router.add_put("/api/career", save_career)
    app.router.add_get("/api/top", top)
    app.router.add_route("OPTIONS", "/{tail:.*}", health)
    app.router.add_get("/ws", play)

    async def start(app):
        await db.open()

    async def stop(app):
        for driver in list(app["server"].online.values()):
            await driver.ws.close()
        await db.close()

    app.on_startup.append(start)
    app.on_cleanup.append(stop)
    return app


if __name__ == "__main__":
    logging.basicConfig(level=logging.INFO)
    url = os.environ.get("DATABASE_URL")
    if not url:
        raise SystemExit("DATABASE_URL is not set")
    web.run_app(create_app(Database(url)), host="0.0.0.0", port=int(os.environ.get("PORT", "10000")), access_log=None)
