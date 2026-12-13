#!/usr/bin/env python3
"""Clean CLI & interactive switcher for multiple ChatGPT/Codex accounts on Windows.

Stores saved account auth.json profiles strictly under %LOCALAPPDATA%/CodexTaskbar/profiles/
(never inside the Git repository). Works seamlessly alongside TaskbarQuota.

Usage:
  python tools/codex_switch.py           # interactive menu
  python tools/codex_switch.py --list    # print accounts & remaining limits
  python tools/codex_switch.py --next    # switch immediately to the next saved account
  python tools/codex_switch.py --add     # add a new account via official `codex login`
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import tempfile
import time
from pathlib import Path
from typing import Any

DATA_DIR = Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "CodexTaskbar"
PROFILES_DIR = DATA_DIR / "profiles"
PROFILES_META_PATH = DATA_DIR / "profiles.json"

CODEX_HOME = Path.home() / ".codex"
CODEX_AUTH = CODEX_HOME / "auth.json"
CREATE_NO_WINDOW = 0x08000000


def find_codex_cmd() -> list[str]:
    js = Path(os.environ.get("APPDATA", "")) / "npm" / "node_modules" / "@openai" / "codex" / "bin" / "codex.js"
    node = shutil.which("node")
    if js.exists() and node:
        return [node, str(js)]
    cmd = shutil.which("codex.cmd") or shutil.which("codex")
    return [cmd] if cmd else ["codex.cmd"]


def atomic_copy(src: Path, dst: Path) -> None:
    dst.parent.mkdir(parents=True, exist_ok=True)
    tmp = dst.with_suffix(dst.suffix + f".tmp_{os.getpid()}")
    shutil.copy2(src, tmp)
    os.replace(tmp, dst)


def slug(text: str) -> str:
    s = re.sub(r"[^a-zA-Z0-9._-]+", "_", text.strip().lower()).strip("_")
    return s[:48] or f"acc_{int(time.time())}"


def fmt_countdown(resets_at: int) -> str:
    if not resets_at:
        return "—"
    rem = max(0, int(resets_at - time.time()))
    if rem <= 0:
        return "0м"
    days, rem = divmod(rem, 86400)
    hours, rem = divmod(rem, 3600)
    mins = max(1 if days == 0 and hours == 0 else 0, rem // 60)
    if days > 0:
        return f"{days}д{hours}ч"
    if hours > 0:
        return f"{hours}ч{mins:02d}м"
    return f"{mins}м"


def query_codex_snapshot(auth_file: Path | None = None, timeout: float = 14.0) -> dict[str, Any]:
    tmp_home: Path | None = None
    env = os.environ.copy()
    try:
        if auth_file is not None:
            if not auth_file.exists():
                return {"ok": False, "error": "auth.json отсутствует"}
            tmp_home = Path(tempfile.mkdtemp(prefix="codex_probe_"))
            shutil.copy2(auth_file, tmp_home / "auth.json")
            env["CODEX_HOME"] = str(tmp_home)

        proc = subprocess.Popen(
            [*find_codex_cmd(), "app-server", "--listen", "stdio://"],
            stdin=subprocess.PIPE,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
            encoding="utf-8",
            errors="replace",
            env=env,
            creationflags=CREATE_NO_WINDOW,
        )
        assert proc.stdin is not None and proc.stdout is not None

        def send(obj: dict[str, Any]) -> None:
            proc.stdin.write(json.dumps(obj) + "\n")
            proc.stdin.flush()

        send({
            "jsonrpc": "2.0", "id": 1, "method": "initialize",
            "params": {"clientInfo": {"name": "codex_switch", "version": "1.0.0"}},
        })
        send({"jsonrpc": "2.0", "method": "initialized", "params": {}})
        send({"jsonrpc": "2.0", "id": 2, "method": "account/read", "params": {"refreshToken": False}})
        send({"jsonrpc": "2.0", "id": 3, "method": "account/rateLimits/read", "params": {}})

        responses: dict[int, dict[str, Any]] = {}
        deadline = time.time() + timeout
        while len(responses) < 3 and time.time() < deadline:
            line = proc.stdout.readline()
            if not line:
                break
            line = line.strip()
            if not line:
                continue
            try:
                msg = json.loads(line)
                if "id" in msg and isinstance(msg["id"], int):
                    responses[msg["id"]] = msg
            except json.JSONDecodeError:
                continue

        try:
            proc.terminate()
            proc.wait(timeout=2)
        except Exception:
            try:
                proc.kill()
            except Exception:
                pass

        if tmp_home is not None and auth_file is not None:
            refreshed = tmp_home / "auth.json"
            if refreshed.exists() and refreshed.stat().st_size > 100:
                try:
                    if refreshed.read_bytes() != auth_file.read_bytes():
                        atomic_copy(refreshed, auth_file)
                except OSError:
                    pass

        r_acc = responses.get(2, {})
        r_lim = responses.get(3, {})
        if "error" in r_lim:
            return {"ok": False, "error": r_lim["error"].get("message", str(r_lim["error"]))}
        if not r_lim.get("result"):
            return {"ok": False, "error": "Нет ответа от codex app-server"}

        acc_res = r_acc.get("result", {})
        acc = acc_res.get("account") or {}
        lim_res = r_lim.get("result", {})
        rl = lim_res.get("rateLimits") or {}
        primary = rl.get("primary") or {}
        secondary = rl.get("secondary") or {}

        p_used = float(primary.get("usedPercent", 0) or 0)
        s_used = float(secondary.get("usedPercent", 0) or 0)
        return {
            "ok": True,
            "fetched_at": int(time.time()),
            "email": acc.get("email") or "ChatGPT Account",
            "plan": (acc.get("planType") or rl.get("planType") or "").upper(),
            "account_id": lim_res.get("accountId") or acc_res.get("userId") or "",
            "primary": {
                "used": p_used,
                "remaining": max(0.0, min(100.0, 100.0 - p_used)),
                "resets_at": int(primary.get("resetsAt") or 0),
            },
            "secondary": {
                "used": s_used,
                "remaining": max(0.0, min(100.0, 100.0 - s_used)),
                "resets_at": int(secondary.get("resetsAt") or 0),
            },
        }
    except Exception as exc:
        return {"ok": False, "error": str(exc)}
    finally:
        if tmp_home is not None:
            shutil.rmtree(tmp_home, ignore_errors=True)


class Store:
    def __init__(self) -> None:
        DATA_DIR.mkdir(parents=True, exist_ok=True)
        PROFILES_DIR.mkdir(parents=True, exist_ok=True)
        self.meta = self._load()

    def _load(self) -> dict[str, Any]:
        if PROFILES_META_PATH.exists():
            try:
                return json.loads(PROFILES_META_PATH.read_text(encoding="utf-8"))
            except Exception:
                pass
        return {"active_id": "", "profiles": {}}

    def save(self) -> None:
        PROFILES_META_PATH.write_text(
            json.dumps(self.meta, ensure_ascii=False, indent=2) + "\n", encoding="utf-8",
        )

    def auth_path(self, pid: str) -> Path:
        return PROFILES_DIR / pid / "auth.json"

    def find_pid(self, email: str, acc_id: str) -> str | None:
        for pid, rec in self.meta.get("profiles", {}).items():
            if acc_id and rec.get("account_id") == acc_id:
                return pid
            if email and rec.get("email", "").lower() == email.lower():
                return pid
        return None

    def sync_active(self) -> dict[str, Any]:
        snap = query_codex_snapshot(auth_file=None)
        if snap.get("ok") and CODEX_AUTH.exists():
            email = snap.get("email", "account")
            acc_id = snap.get("account_id", "")
            pid = self.find_pid(email, acc_id) or slug(email)
            atomic_copy(CODEX_AUTH, self.auth_path(pid))
            rec = self.meta.setdefault("profiles", {}).get(pid, {})
            rec.update({
                "id": pid,
                "email": email,
                "plan": snap.get("plan", ""),
                "account_id": acc_id,
                "last_snapshot": snap,
            })
            self.meta["profiles"][pid] = rec
            self.meta["active_id"] = pid
            self.save()
        return snap

    def refresh_all(self) -> None:
        self.sync_active()
        active_id = self.meta.get("active_id", "")
        for pid in list(self.meta.get("profiles", {}).keys()):
            if pid == active_id:
                continue
            snap = query_codex_snapshot(auth_file=self.auth_path(pid))
            if snap.get("ok"):
                rec = self.meta["profiles"][pid]
                rec["email"] = snap.get("email") or rec.get("email", "")
                rec["plan"] = snap.get("plan") or rec.get("plan", "")
                rec["last_snapshot"] = snap
                self.save()

    def switch_to(self, target_pid: str) -> tuple[bool, str]:
        profiles = self.meta.get("profiles", {})
        if target_pid not in profiles:
            return False, "Профиль не найден"
        target_auth = self.auth_path(target_pid)
        if not target_auth.exists():
            return False, "Нет файла авторизации для этого профиля"

        cur_pid = self.meta.get("active_id", "")
        if cur_pid and cur_pid in profiles and CODEX_AUTH.exists():
            try:
                atomic_copy(CODEX_AUTH, self.auth_path(cur_pid))
            except OSError:
                pass

        atomic_copy(target_auth, CODEX_AUTH)
        self.meta["active_id"] = target_pid
        self.save()
        return True, profiles[target_pid].get("email", target_pid)

    def add_via_login(self) -> tuple[bool, str]:
        tmp_home = Path(tempfile.mkdtemp(prefix="codex_login_"))
        env = os.environ.copy()
        env["CODEX_HOME"] = str(tmp_home)
        print("\nОткрываю браузер для входа во 2-й аккаунт ChatGPT (codex login)...")
        try:
            proc = subprocess.run([*find_codex_cmd(), "login"], env=env, timeout=240)
            new_auth = tmp_home / "auth.json"
            if proc.returncode != 0 or not new_auth.exists():
                return False, "Вход не завершён или отменён."
            snap = query_codex_snapshot(auth_file=new_auth)
            if not snap.get("ok"):
                return False, snap.get("error", "Не удалось прочитать аккаунт")
            email = snap.get("email", f"account_{int(time.time())}")
            acc_id = snap.get("account_id", "")
            pid = self.find_pid(email, acc_id) or slug(email)
            atomic_copy(new_auth, self.auth_path(pid))
            rec = self.meta.setdefault("profiles", {}).get(pid, {})
            rec.update({
                "id": pid,
                "email": email,
                "plan": snap.get("plan", ""),
                "account_id": acc_id,
                "last_snapshot": snap,
            })
            self.meta["profiles"][pid] = rec
            self.save()
            return True, f"Добавлен аккаунт: {email} ({snap.get('plan', '')})"
        except subprocess.TimeoutExpired:
            return False, "Время ожидания входа истекло."
        finally:
            shutil.rmtree(tmp_home, ignore_errors=True)


def print_table(store: Store) -> list[dict[str, Any]]:
    profiles = list(store.meta.get("profiles", {}).values())
    active_id = store.meta.get("active_id", "")
    print("\n=== ChatGPT / Codex — Аккаунты и лимиты ===")
    if not profiles:
        print("  Нет сохранённых аккаунтов. Нажмите [A] чтобы войти.")
        return []
    for idx, p in enumerate(profiles, start=1):
        mark = "[WORKING]" if p["id"] == active_id else "         "
        email = p.get("email", p["id"])
        plan = f"({p['plan']})" if p.get("plan") else ""
        snap = p.get("last_snapshot")
        if snap and snap.get("ok"):
            p_r = snap["primary"]["remaining"]
            s_r = snap["secondary"]["remaining"]
            p_t = fmt_countdown(snap["primary"]["resets_at"])
            s_t = fmt_countdown(snap["secondary"]["resets_at"])
            lim = f"5H: {p_r:3.0f}% ({p_t:>6}) | W: {s_r:3.0f}% ({s_t:>6})"
        else:
            lim = "лимиты не загружены"
        print(f"  [{idx}] {mark} {email:<26} {plan:<7} | {lim}")
    return profiles


def main() -> None:
    parser = argparse.ArgumentParser(description="Switch between ChatGPT/Codex accounts")
    parser.add_argument("--list", action="store_true", help="Show accounts and exit")
    parser.add_argument("--next", action="store_true", help="Switch immediately to the next account")
    parser.add_argument("--add", action="store_true", help="Add a new account via codex login")
    args = parser.parse_args()

    store = Store()
    store.sync_active()

    if args.list:
        print_table(store)
        return

    if args.add:
        ok, msg = store.add_via_login()
        print(msg)
        raise SystemExit(0 if ok else 1)

    if args.next:
        pids = list(store.meta.get("profiles", {}).keys())
        if len(pids) < 2:
            print("Нужно минимум 2 аккаунта. Запустите SwitchCodex.bat и нажмите [A] для добавления 2-го.")
            raise SystemExit(1)
        cur = store.meta.get("active_id", "")
        idx = (pids.index(cur) + 1) % len(pids) if cur in pids else 0
        ok, info = store.switch_to(pids[idx])
        if ok:
            store.sync_active()
            print(f"Переключено на: {info}")
            print_table(store)
        else:
            print(f"Ошибка: {info}")
        return

    # Interactive mode
    while True:
        profiles = print_table(store)
        print("\nКоманды: [1..N] переключить | [A] добавить 2-й аккаунт | [R] обновить все | [Q] выход")
        try:
            choice = input("> ").strip().lower()
        except (EOFError, KeyboardInterrupt):
            break
        if choice in ("q", "exit", ""):
            break
        if choice == "a":
            ok, msg = store.add_via_login()
            print(msg)
        elif choice == "r":
            print("Обновляю лимиты всех сохранённых аккаунтов...")
            store.refresh_all()
        elif choice.isdigit():
            i = int(choice) - 1
            if 0 <= i < len(profiles):
                ok, info = store.switch_to(profiles[i]["id"])
                if ok:
                    print(f"✓ Активный аккаунт: {info} (TaskbarQuota обновится автоматически)")
                    store.sync_active()
                else:
                    print(f"Ошибка: {info}")
            else:
                print("Нет такого номера.")
        else:
            print("Неизвестная команда.")


if __name__ == "__main__":
    main()
