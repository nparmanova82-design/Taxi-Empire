"""Accounts, sessions, careers and the online table, in Postgres."""
import asyncio
import base64
import hashlib
import hmac
import json
import os
import secrets
from datetime import datetime, timedelta, timezone

import asyncpg

SCHEMA = """
CREATE TABLE IF NOT EXISTS players (
    id BIGSERIAL PRIMARY KEY,
    name TEXT NOT NULL,
    name_key TEXT NOT NULL UNIQUE,
    pass_hash TEXT NOT NULL,
    created TIMESTAMPTZ NOT NULL DEFAULT now(),
    last_seen TIMESTAMPTZ
);
CREATE TABLE IF NOT EXISTS sessions (
    token_hash TEXT PRIMARY KEY,
    player_id BIGINT NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    expires TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS sessions_player ON sessions(player_id);
CREATE TABLE IF NOT EXISTS careers (
    player_id BIGINT PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE,
    data JSONB NOT NULL,
    updated TIMESTAMPTZ NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS online_stats (
    player_id BIGINT PRIMARY KEY REFERENCES players(id) ON DELETE CASCADE,
    earned BIGINT NOT NULL DEFAULT 0,
    orders INT NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS paid_orders (
    order_id TEXT PRIMARY KEY,
    player_id BIGINT NOT NULL REFERENCES players(id) ON DELETE CASCADE,
    amount INT NOT NULL,
    paid_at TIMESTAMPTZ NOT NULL DEFAULT now()
);
"""

SESSION_DAYS = 60
SCRYPT = dict(n=2 ** 14, r=8, p=1, dklen=32)


def _hash_password(password: str) -> str:
    salt = os.urandom(16)
    digest = hashlib.scrypt(password.encode(), salt=salt, maxmem=64 * 1024 * 1024, **SCRYPT)
    return "scrypt$" + base64.b64encode(salt).decode() + "$" + base64.b64encode(digest).decode()


def _check_password(password: str, stored: str) -> bool:
    try:
        kind, salt, digest = stored.split("$")
        if kind != "scrypt":
            return False
        mine = hashlib.scrypt(password.encode(), salt=base64.b64decode(salt), maxmem=64 * 1024 * 1024, **SCRYPT)
        return hmac.compare_digest(mine, base64.b64decode(digest))
    except (ValueError, TypeError):
        return False


_DUMMY = _hash_password("not a real password")


def _token_key(token: str) -> str:
    return hashlib.sha256(token.encode()).hexdigest()


def name_key(name: str) -> str:
    return " ".join(name.split()).casefold()


class Database:
    def __init__(self, url: str):
        self.url = url
        self.pool = None

    async def open(self):
        # Render gives a postgresql:// URL on its private network; asyncpg reads it as it is
        self.pool = await asyncpg.create_pool(self.url, min_size=1, max_size=5, command_timeout=10)
        async with self.pool.acquire() as c:
            await c.execute(SCHEMA)
            await c.execute("DELETE FROM sessions WHERE expires < now()")

    async def close(self):
        if self.pool:
            await self.pool.close()

    # ------------------------------------------------------------ accounts
    async def register(self, name: str, password: str):
        """Returns (player id, token), or None when the name is taken."""
        stored = await asyncio.get_running_loop().run_in_executor(None, _hash_password, password)
        async with self.pool.acquire() as c:
            row = await c.fetchrow(
                "INSERT INTO players(name, name_key, pass_hash, last_seen) VALUES($1, $2, $3, now()) "
                "ON CONFLICT (name_key) DO NOTHING RETURNING id", name, name_key(name), stored)
            if row is None:
                return None
            await c.execute("INSERT INTO online_stats(player_id) VALUES($1) ON CONFLICT DO NOTHING", row["id"])
            return row["id"], await self._new_session(c, row["id"])

    async def login(self, name: str, password: str):
        """Returns (player id, shown name, token), or None for a wrong name or password."""
        async with self.pool.acquire() as c:
            row = await c.fetchrow("SELECT id, name, pass_hash FROM players WHERE name_key = $1", name_key(name))
        # an unknown name costs the same time as a wrong password; hashing runs off the event loop
        stored = row["pass_hash"] if row else _DUMMY
        ok = await asyncio.get_running_loop().run_in_executor(None, _check_password, password, stored)
        if not row or not ok:
            return None
        async with self.pool.acquire() as c:
            await c.execute("UPDATE players SET last_seen = now() WHERE id = $1", row["id"])
            return row["id"], row["name"], await self._new_session(c, row["id"])

    async def _new_session(self, c, player_id: int) -> str:
        token = secrets.token_urlsafe(32)
        expires = datetime.now(timezone.utc) + timedelta(days=SESSION_DAYS)
        await c.execute("INSERT INTO sessions(token_hash, player_id, expires) VALUES($1, $2, $3)", _token_key(token), player_id, expires)
        return token

    async def player_for(self, token: str):
        """(id, name) of a live session, or None."""
        if not token or len(token) > 100:
            return None
        async with self.pool.acquire() as c:
            row = await c.fetchrow(
                "SELECT p.id, p.name FROM sessions s JOIN players p ON p.id = s.player_id "
                "WHERE s.token_hash = $1 AND s.expires > now()", _token_key(token))
        return (row["id"], row["name"]) if row else None

    async def logout(self, token: str):
        async with self.pool.acquire() as c:
            await c.execute("DELETE FROM sessions WHERE token_hash = $1", _token_key(token))

    # ------------------------------------------------------------ career
    async def career(self, player_id: int):
        async with self.pool.acquire() as c:
            row = await c.fetchrow("SELECT data FROM careers WHERE player_id = $1", player_id)
        return json.loads(row["data"]) if row else None

    async def save_career(self, player_id: int, data: dict):
        async with self.pool.acquire() as c:
            await c.execute(
                "INSERT INTO careers(player_id, data, updated) VALUES($1, $2::jsonb, now()) "
                "ON CONFLICT (player_id) DO UPDATE SET data = EXCLUDED.data, updated = now()",
                player_id, json.dumps(data))

    # ------------------------------------------------------------ online
    async def pay(self, order_id: str, player_id: int, amount: int) -> bool:
        """Records an online payment once; False if this order was already paid."""
        async with self.pool.acquire() as c:
            async with c.transaction():
                row = await c.fetchrow(
                    "INSERT INTO paid_orders(order_id, player_id, amount) VALUES($1, $2, $3) ON CONFLICT DO NOTHING RETURNING order_id",
                    order_id, player_id, amount)
                if row is None:
                    return False
                await c.execute(
                    "INSERT INTO online_stats(player_id, earned, orders) VALUES($1, $2, 1) "
                    "ON CONFLICT (player_id) DO UPDATE SET earned = online_stats.earned + $2, orders = online_stats.orders + 1",
                    player_id, amount)
                return True

    async def stats(self, player_id: int):
        async with self.pool.acquire() as c:
            row = await c.fetchrow("SELECT earned, orders FROM online_stats WHERE player_id = $1", player_id)
        return {"earned": row["earned"], "orders": row["orders"]} if row else {"earned": 0, "orders": 0}

    async def top(self, limit=10):
        async with self.pool.acquire() as c:
            rows = await c.fetch(
                "SELECT p.name, s.earned, s.orders FROM online_stats s JOIN players p ON p.id = s.player_id "
                "WHERE s.orders > 0 ORDER BY s.earned DESC, s.orders DESC LIMIT $1", limit)
        return [{"name": r["name"], "earned": r["earned"], "orders": r["orders"]} for r in rows]
