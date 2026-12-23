"""Runs the real server against a real Postgres. Set TEST_DATABASE_URL to an empty database.

    TEST_DATABASE_URL=postgresql://... python -m unittest discover -s tests -v
"""
import asyncio
import base64
import json
import os
import sys
import time
import unittest

from aiohttp import ClientSession
from aiohttp.test_utils import TestServer

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import app as appmod  # noqa: E402
import city as citymod  # noqa: E402
from db import Database  # noqa: E402

URL = os.environ.get("TEST_DATABASE_URL")


@unittest.skipUnless(URL, "TEST_DATABASE_URL is not set")
class ServerTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.db = Database(URL)
        self.city = citymod.City()
        self.city.car_ranks.update({"karvon_s1": 0, "lux_test": 5})
        app = appmod.create_app(self.db, self.city, max_speed=400.0)
        self.server = TestServer(app)
        await self.server.start_server()
        async with self.db.pool.acquire() as c:
            await c.execute("TRUNCATE players, sessions, careers, online_stats, paid_orders RESTART IDENTITY CASCADE")
        self.app = app
        self.http = ClientSession()
        self.base = str(self.server.make_url(""))

    async def asyncTearDown(self):
        await self.http.close()
        await self.server.close()

    # ------------------------------------------------------------ helpers
    async def post(self, path, body, token=None):
        headers = {"Authorization": "Bearer " + token} if token else {}
        async with self.http.post(self.base + path, json=body, headers=headers) as r:
            return r.status, await r.json()

    async def account(self, name, password="secret123"):
        status, body = await self.post("/api/register", {"name": name, "password": password})
        self.assertEqual(status, 200, body)
        return body["token"]

    async def connect(self, token, car="matiz"):
        ws = await self.http.ws_connect(self.base + "/ws")
        await ws.send_json({"t": "auth", "token": token, "car": car})
        welcome = await self.until(ws, "welcome")
        return ws, welcome

    async def until(self, ws, kind, timeout=5.0, check=lambda m: True):
        end = time.monotonic() + timeout
        while time.monotonic() < end:
            msg = await ws.receive(timeout=end - time.monotonic())
            if msg.type.name != "TEXT":
                raise AssertionError(f"socket closed while waiting for {kind}")
            m = json.loads(msg.data)
            if m.get("t") == kind and check(m):
                return m
        raise AssertionError(f"no {kind} message")

    async def place(self, ws, x, z, reset=True, speed=0.0, car="matiz"):
        await ws.send_json({"t": "state", "p": [x, 0.3, z], "r": 0, "v": speed, "car": car, "reset": reset})
        await asyncio.sleep(0.05)

    def room(self):
        return self.app["server"].rooms[0]

    def inject(self, cls="Economy", frm=(2, 2, 0, 40.0), to=(6, 6, 1, 30.0)):
        tariff = next(t for t in citymod.TARIFFS if t.cls == cls)
        a, b = citymod.RoadPoint(*frm), citymod.RoadPoint(*to)
        order = appmod.Order(tariff, a, b, self.city.distance(a, b), 50, time.monotonic() + 300)
        self.room().orders[order.id] = order
        return order

    # ------------------------------------------------------------ accounts
    async def test_register_login_and_logout(self):
        token = await self.account("Алишер")
        status, body = await self.post("/api/register", {"name": "алишер", "password": "another1"})
        self.assertEqual((status, body["error"]), (409, "name_taken"), "names differ only by case")
        self.assertEqual((await self.post("/api/register", {"name": "ab", "password": "secret123"}))[0], 400)
        self.assertEqual((await self.post("/api/register", {"name": "Bobur", "password": "123"}))[0], 400)
        self.assertEqual((await self.post("/api/login", {"name": "Алишер", "password": "wrong-one"}))[0], 401)
        status, body = await self.post("/api/login", {"name": "алишер", "password": "secret123"})
        self.assertEqual(status, 200)
        self.assertEqual(body["name"], "Алишер")
        async with self.http.get(self.base + "/api/me", headers={"Authorization": "Bearer " + token}) as r:
            self.assertEqual(r.status, 200)
            self.assertEqual((await r.json())["name"], "Алишер")
        await self.post("/api/logout", {}, token)
        async with self.http.get(self.base + "/api/me", headers={"Authorization": "Bearer " + token}) as r:
            self.assertEqual(r.status, 401, "a logged out token must stop working")

    async def test_passwords_are_not_stored_in_clear(self):
        await self.account("Dilnoza", "my-secret-77")
        async with self.db.pool.acquire() as c:
            stored = await c.fetchval("SELECT pass_hash FROM players")
            tokens = await c.fetch("SELECT token_hash FROM sessions")
        self.assertNotIn("my-secret-77", stored)
        self.assertTrue(stored.startswith("scrypt$"))
        self.assertEqual(len(tokens[0]["token_hash"]), 64)

    async def test_too_many_logins_are_slowed_down(self):
        codes = [(await self.post("/api/login", {"name": "Nobody", "password": "wrong-pass"}))[0] for _ in range(21)]
        self.assertEqual(codes[0], 401)
        self.assertEqual(codes[-1], 429)

    async def test_career_is_kept_on_the_server(self):
        token = await self.account("Timur")
        headers = {"Authorization": "Bearer " + token}
        career = {"cash": 1234, "level": 3, "cars": ["karvon_s1"], "paidOrders": []}
        async with self.http.put(self.base + "/api/career", json={"data": career}, headers=headers) as r:
            self.assertEqual(r.status, 200)
        async with self.http.get(self.base + "/api/me", headers=headers) as r:
            me = await r.json()
            self.assertEqual((me["career"], me["has_career"], me["earned"], me["orders"]), (career, True, 0, 0))
        async with self.http.put(self.base + "/api/career", json={"data": {"x": "y" * 20000}}, headers=headers) as r:
            self.assertEqual(r.status, 400)
        async with self.http.put(self.base + "/api/career", json={"data": career}) as r:
            self.assertEqual(r.status, 401)

    # ------------------------------------------------------------ the shared city
    async def test_two_drivers_see_each_other(self):
        a, b = await self.account("Anvar"), await self.account("Bekzod")
        wa, _ = await self.connect(a)
        wb, welcome = await self.connect(b)
        self.assertEqual([d["name"] for d in welcome["drivers"]], ["Anvar"])
        await self.until(wa, "join", check=lambda m: m["name"] == "Bekzod")
        await self.place(wa, 10.0, 20.0)
        cars = await self.until(wb, "cars", check=lambda m: any(c["x"] == 10.0 for c in m["cars"]))
        mine = next(c for c in cars["cars"] if c["x"] == 10.0)
        self.assertEqual(mine["z"], 20.0)
        # offers appear near the drivers
        offers = await self.until(wb, "offers", timeout=8, check=lambda m: len(m["offers"]) >= 3)
        self.assertTrue(all(260 <= o["trip"] <= 1500 for o in offers["offers"]))
        await wa.close()
        await self.until(wb, "leave")
        await wb.close()

    async def test_radio_voice_goes_to_the_other_drivers_only(self):
        a, b = await self.account("Dilshod"), await self.account("Eldor")
        wa, _ = await self.connect(a)
        wb, _ = await self.connect(b)
        chunk = base64.b64encode(bytes(range(256)) * 8).decode()   # a quarter second of mu-law
        await wa.send_json({"t": "voice", "d": chunk, "end": False, "n": 1})
        await wa.send_json({"t": "voice", "d": "", "end": True, "n": 1})
        heard = await self.until(wb, "voice")
        self.assertEqual((heard["name"], heard["d"], heard["end"]), ("Dilshod", chunk, False))
        self.assertTrue((await self.until(wb, "voice"))["end"])
        # too big a piece, or too much in one second, is dropped
        await wa.send_json({"t": "voice", "d": "A" * 5000, "end": False, "n": 2})
        for _ in range(8):
            await wa.send_json({"t": "voice", "d": chunk, "end": False, "n": 3})
        got = []
        try:
            while True:
                got.append(await self.until(wb, "voice", timeout=0.6))
        except (AssertionError, asyncio.TimeoutError):
            pass
        self.assertTrue(all(len(m["d"]) <= 3600 for m in got))
        self.assertLessEqual(len(got), 16000 // len(chunk))
        # the speaker does not hear themselves
        with self.assertRaises((AssertionError, asyncio.TimeoutError)):
            await self.until(wa, "voice", timeout=0.5)
        await wa.close()
        await wb.close()

    async def test_a_car_cannot_teleport(self):
        a, b = await self.account("Sardor"), await self.account("Jasur")
        wa, _ = await self.connect(a)
        wb, _ = await self.connect(b)
        await self.place(wa, 0.0, 0.0)
        await self.place(wa, 300.0, 0.0, reset=False)
        await asyncio.sleep(0.25)
        cars = await self.until(wb, "cars", check=lambda m: bool(m["cars"]))
        sardor = cars["cars"][0]
        self.assertEqual(sardor["x"], 0.0, "a jump of 300 m in a moment was accepted")
        await wa.close()
        await wb.close()

    async def test_first_driver_at_the_client_gets_the_order_and_is_paid_once(self):
        a, b = await self.account("Rustam"), await self.account("Shahzod")
        wa, _ = await self.connect(a)
        wb, _ = await self.connect(b)
        order = self.inject()
        pickup, drop = self.city.position(order.frm), self.city.position(order.to)

        # far away: refused
        await self.place(wa, pickup[0] + 60, pickup[1])
        await wa.send_json({"t": "pickup", "id": order.id})
        self.assertEqual((await self.until(wa, "pickup_no"))["why"], "far")
        # both arrive, A asks first
        await self.place(wa, pickup[0] + 3, pickup[1])
        await self.place(wb, pickup[0] - 3, pickup[1])
        await wa.send_json({"t": "pickup", "id": order.id})
        await self.until(wa, "pickup_ok")
        taken = await self.until(wb, "taken")
        self.assertEqual((taken["id"], taken["by"]), (order.id, "Rustam"))
        await wb.send_json({"t": "pickup", "id": order.id})
        self.assertEqual((await self.until(wb, "pickup_no"))["why"], "taken")

        # cannot be delivered from the pickup spot, nor straight after the pickup
        await wa.send_json({"t": "deliver", "id": order.id, "stars": 5})
        self.assertEqual((await self.until(wa, "deliver_no"))["why"], "far")
        for k in range(1, 51):   # drive there in plausible steps
            await self.place(wa, pickup[0] + (drop[0] - pickup[0]) * k / 50, pickup[1] + (drop[1] - pickup[1]) * k / 50, reset=False)
        wait = max(4.0, order.trip_m / 400.0) - (time.monotonic() - order.picked_at)
        await wa.send_json({"t": "deliver", "id": order.id, "stars": 5})
        if wait > 0.3:
            self.assertEqual((await self.until(wa, "deliver_no"))["why"], "fast")
            await asyncio.sleep(wait + 0.1)
            await wa.send_json({"t": "deliver", "id": order.id, "stars": 5})
        paid = await self.until(wa, "paid")
        self.assertEqual(paid["fare"], 50)
        self.assertEqual(paid["tip"], round(50 * 0.25))
        self.assertEqual((paid["earned"], paid["orders"]), (50 + 12, 1))
        await wa.send_json({"t": "deliver", "id": order.id, "stars": 5})
        self.assertEqual((await self.until(wa, "deliver_no"))["why"], "gone", "an order was paid twice")
        top = await self.until(wb, "top")
        self.assertEqual((top["top"][0]["name"], top["top"][0]["earned"]), ("Rustam", 62))
        await wa.close()
        await wb.close()

    async def test_clients_fit_the_cars_in_the_city(self):
        a = await self.account("Lola")
        wa, _ = await self.connect(a)
        await self.place(wa, 0.0, 0.0)
        offers = await self.until(wa, "offers", timeout=8, check=lambda m: len(m["offers"]) >= 3)
        self.assertTrue(all(o["cls"] in ("Economy", "Station", "Urgent") for o in offers["offers"]), offers["offers"])
        await wa.close()

    async def test_business_clients_need_a_better_car(self):
        a = await self.account("Nodira")
        wa, _ = await self.connect(a)
        order = self.inject("Business")
        pickup = self.city.position(order.frm)
        await self.place(wa, pickup[0], pickup[1])
        await wa.send_json({"t": "pickup", "id": order.id})
        self.assertEqual((await self.until(wa, "pickup_no"))["why"], "class")
        await self.place(wa, pickup[0], pickup[1], car="lux_test")
        await wa.send_json({"t": "pickup", "id": order.id})
        await self.until(wa, "pickup_ok")
        await wa.close()

    async def test_one_connection_per_account(self):
        token = await self.account("Malika")
        first, _ = await self.connect(token)
        second, _ = await self.connect(token)
        self.assertEqual((await self.until(first, "error"))["why"], "elsewhere")
        await second.close()

    async def test_bad_token_is_refused(self):
        ws = await self.http.ws_connect(self.base + "/ws")
        await ws.send_json({"t": "auth", "token": "nonsense"})
        self.assertEqual((await self.until(ws, "error"))["why"], "login")
        await ws.close()


if __name__ == "__main__":
    unittest.main()
