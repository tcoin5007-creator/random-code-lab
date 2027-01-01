#!/usr/bin/env python3
"""Start the API locally and verify the foundation endpoints."""

from __future__ import annotations

import json
import os
import re
import subprocess
import shutil
import tempfile
import sys
import time
from pathlib import Path
from urllib.error import URLError
from urllib.request import urlopen

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "src/PersonalOfficeSuite.Api/PersonalOfficeSuite.Api.csproj"
BASE_URL = "http://127.0.0.1:5077"


def request_json(path: str) -> tuple[int, dict]:
    with urlopen(f"{BASE_URL}{path}", timeout=2) as response:
        payload = json.loads(response.read().decode("utf-8"))
        return response.status, payload


def request_text(path: str) -> tuple[int, str, str]:
    with urlopen(f"{BASE_URL}{path}", timeout=2) as response:
        body = response.read().decode("utf-8")
        return response.status, response.headers.get("Content-Type", ""), body


def main() -> int:
    env = os.environ.copy()
    env["ASPNETCORE_URLS"] = BASE_URL
    env["ASPNETCORE_ENVIRONMENT"] = "Development"
    data_directory = tempfile.mkdtemp(prefix="pos-api-smoke-")
    env["POS_DATA_DIRECTORY"] = data_directory

    process = subprocess.Popen(
        ["dotnet", "run", "--configuration", "Release", "--no-build", "--no-launch-profile", "--project", str(PROJECT)],
        cwd=PROJECT.parent,
        env=env,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
    )

    try:
        ready = False
        for _ in range(40):
            if process.poll() is not None:
                output = process.stdout.read() if process.stdout else ""
                raise RuntimeError(f"API process exited before becoming ready.\n{output}")
            try:
                with urlopen(f"{BASE_URL}/health/live", timeout=1) as response:
                    if response.status == 200:
                        ready = True
                        break
            except (URLError, TimeoutError):
                time.sleep(0.5)

        if not ready:
            raise TimeoutError("API did not become ready within 20 seconds.")

        status_code, status = request_json("/api/v1/system/status")
        if status_code != 200:
            raise AssertionError(f"Unexpected status endpoint HTTP code: {status_code}")
        if status.get("productName") != "Personal Office Suite":
            raise AssertionError("API returned an unexpected product name.")
        if status.get("phase") != "workspace-runtime":
            raise AssertionError("API returned an unexpected phase.")
        engines = status.get("engines")
        if not isinstance(engines, list) or len(engines) != 6:
            raise AssertionError("API must publish exactly six engine descriptors.")
        expected_partial = {"word", "excel", "powerpoint", "outlook", "access", "onenote"}
        partial_engines = [item for item in engines if item.get("id") in expected_partial]
        planned_engines = [item for item in engines if item.get("id") not in expected_partial]
        if {item.get("id") for item in partial_engines} != expected_partial:
            raise AssertionError("The API must expose exactly the six bounded Word, Excel, PowerPoint, Outlook, Access and OneNote implementation slices.")
        if any(item.get("lifecycleStatus") != "partial" for item in partial_engines):
            raise AssertionError("All six engines must be reported as partial, not complete, until the full compatibility/release matrix is proven.")
        if any(item.get("lifecycleStatus") != "planned" for item in planned_engines):
            raise AssertionError("Engines without an implementation slice must remain planned.")

        _, discovered = request_json("/api/v1/engines")
        if len(discovered) != 6:
            raise AssertionError("The engine discovery endpoint returned an invalid catalog.")

        ui_status, ui_type, html = request_text("/")
        if ui_status != 200 or "text/html" not in ui_type.lower():
            raise AssertionError("The API host must serve the compiled workspace index at /.")
        if '<div id="root"></div>' not in html:
            raise AssertionError("The workspace HTML root element is missing.")

        script_paths = re.findall(r'<script[^>]+src="([^"]+)"', html)
        style_paths = re.findall(r'<link[^>]+href="([^"]+\.css)"', html)
        if not script_paths or not style_paths:
            raise AssertionError("The compiled workspace JavaScript and CSS assets were not linked.")

        script_path = script_paths[0]
        style_path = style_paths[0]
        if not script_path.startswith("/assets/") or not style_path.startswith("/assets/"):
            raise AssertionError("Workspace assets must be served from same-origin /assets paths.")

        _, script_type, script_body = request_text(script_path)
        _, style_type, style_body = request_text(style_path)
        if "javascript" not in script_type.lower() or "Personal Office Suite" not in script_body:
            raise AssertionError("The compiled workspace JavaScript asset is missing or invalid.")
        if "text/css" not in style_type.lower() or "prefers-reduced-motion" not in style_body:
            raise AssertionError("The compiled workspace stylesheet or accessibility rules are missing.")

        print("PASS: liveness, system status, engine discovery and compiled same-origin workspace assets.")
        return 0
    finally:
        process.terminate()
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait(timeout=5)
        shutil.rmtree(data_directory, ignore_errors=True)


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:  # Report one actionable failure to CI.
        print(f"API smoke test failed: {exc}", file=sys.stderr)
        raise SystemExit(1)
