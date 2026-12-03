"""PRO-09A production-image image intake and media-limit acceptance."""

import base64
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request
from concurrent.futures import ThreadPoolExecutor
from http.cookiejar import CookieJar


JPEG = base64.b64decode(
    "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAP//////////////////////////////////////////////////////////////////////////////////////2wBDAf//////////////////////////////////////////////////////////////////////////////////////wAARCAABAAEDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAf/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oADAMBAAIQAxAAAAH/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oACAEBAAEFAqf/xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oACAEDAQE/AX//xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oACAECAQE/AX//xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oACAEBAAE/GP/Z"
)
PNG = base64.b64decode(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
)
WEBP = base64.b64decode(
    "UklGRiYAAABXRUJQVlA4IBoAAAAwAQCdASoBAAEAAMASJaQAA3AA/v7deAAAAA=="
)


def request_json(opener, url, payload=None, method="POST", csrf=None):
    headers = {"Content-Type": "application/json"}
    if csrf:
        headers["X-CSRF-TOKEN"] = csrf
    data = None if payload is None else json.dumps(payload).encode()
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    with opener.open(req, timeout=30) as response:
        return response.status, json.load(response)


def upload(url, cookies, csrf, filename, content_type, content):
    boundary = "----emg-pro09a-boundary"
    body = (
        f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{filename}\"\r\n"
        f"Content-Type: {content_type}\r\n\r\n"
    ).encode() + content + f"\r\n--{boundary}--\r\n".encode()
    req = urllib.request.Request(
        url,
        data=body,
        headers={
            "Content-Type": f"multipart/form-data; boundary={boundary}",
            "X-CSRF-TOKEN": csrf,
            "Cookie": cookies,
        },
        method="POST",
    )
    try:
        with urllib.request.urlopen(req, timeout=30) as response:
            return response.status, response.read()
    except urllib.error.HTTPError as error:
        return error.code, error.read()


def cookie_header(jar):
    return "; ".join(f"{cookie.name}={cookie.value}" for cookie in jar)


def main():
    image = os.environ["EMG_PRO09A_IMAGE"]
    connection = os.environ["EMG_PRO09A_CONNECTION"]
    origin = os.environ.get("EMG_PRO09A_ORIGIN", "http://127.0.0.1:18090")
    password = os.environ.get("EMG_PRO09A_PASSWORD", "PRO09A-Disposable-Password-2026!")
    container = None
    env = {
        "ASPNETCORE_ENVIRONMENT": "Development",
        "DOTNET_ENVIRONMENT": "Development",
        "ASPNETCORE_URLS": origin,
        "ConnectionStrings__EmgDb": connection,
        "Database__ApplyMigrations": "true",
        "Security__BootstrapAdmin__Enabled": "true",
        "Security__BootstrapAdmin__UserName": "pro09a-admin",
        "Security__BootstrapAdmin__DisplayName": "PRO-09A",
        "Security__BootstrapAdmin__Email": "pro09a@example.test",
        "Security__BootstrapAdmin__Password": password,
    }
    try:
        args = ["docker", "run", "--rm", "--detach", "--network", "host"]
        for key, value in env.items():
            args.extend(["--env", f"{key}={value}"])
        args.append(image)
        container = subprocess.check_output(args, text=True).strip()
        health = origin + "/api/health"
        for _ in range(120):
            if subprocess.run(["docker", "inspect", "-f", "{{.State.Running}}", container], capture_output=True, text=True).stdout.strip() != "true":
                logs = subprocess.run(["docker", "logs", container], capture_output=True, text=True).stdout
                raise RuntimeError("production-equivalent backend image exited during startup:\n" + logs)
            try:
                with urllib.request.urlopen(health, timeout=2) as response:
                    if response.status == 200:
                        break
            except Exception:
                time.sleep(0.5)
        else:
            logs = subprocess.run(["docker", "logs", container], capture_output=True, text=True).stdout
            raise RuntimeError("backend image health check timed out:\n" + logs)

        jar = CookieJar()
        opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar))
        with opener.open(origin + "/api/account/csrf", timeout=15):
            pass
        csrf = next(cookie.value for cookie in jar if cookie.name == "emg_csrf")
        request_json(opener, origin + "/api/account/login", {"email": "pro09a@example.test", "password": password}, csrf=csrf)
        changed = "PRO09A-Disposable-Changed-Password-2026!"
        request_json(opener, origin + "/api/account/change-password", {"currentPassword": password, "newPassword": changed}, csrf=csrf)
        request_json(opener, origin + "/api/account/login", {"email": "pro09a@example.test", "password": changed}, csrf=csrf)
        csrf = next(cookie.value for cookie in jar if cookie.name == "emg_csrf")

        _, project = request_json(opener, origin + "/api/projects", {"name": "PRO-09A image QA", "code": "PRO09AIMG", "clientName": "Disposable", "projectType": "Structural", "officeSharePercentage": 0}, csrf=csrf)
        project_id = project["id"]
        _, update = request_json(opener, origin + f"/api/projects/{project_id}/execution/updates", {"title": "Image QA", "awaitingMedia": True}, csrf=csrf)
        update_id = update["id"]
        media_url = origin + f"/api/execution-updates/{update_id}/media"
        cookies = cookie_header(jar)

        for filename, content_type, content in (("qa.jpg", "image/jpeg", JPEG), ("qa.png", "image/png", PNG), ("qa.webp", "image/webp", WEBP)):
            status, body = upload(media_url, cookies, csrf, filename, content_type, content)
            if status != 200:
                raise AssertionError(f"{filename} upload returned HTTP {status}: {body[:500]!r}")

        _, limited_update = request_json(opener, origin + f"/api/projects/{project_id}/execution/updates", {"title": "Photo limit QA", "awaitingMedia": True}, csrf=csrf)
        limited_url = origin + f"/api/execution-updates/{limited_update['id']}/media"
        with ThreadPoolExecutor(max_workers=11) as executor:
            results = list(executor.map(lambda index: upload(limited_url, cookies, csrf, f"photo-{index}.png", "image/png", PNG), range(11)))
        successes = sum(status == 200 for status, _ in results)
        if successes != 10:
            raise AssertionError(f"expected exactly 10 concurrent photo uploads to succeed, got {successes}: {[status for status, _ in results]}")
        if sum(status != 200 for status, _ in results) != 1:
            raise AssertionError(f"expected exactly one rejected 11th upload: {[status for status, _ in results]}")
        print("PRO-09A SkiaSharp image acceptance: authenticated JPEG/PNG/WebP PASS")
        print("PRO-09A ten-photo concurrent limit: 10 accepted, 1 rejected PASS")
    finally:
        if container:
            subprocess.run(["docker", "logs", container], check=False)
            subprocess.run(["docker", "stop", container], check=False, stdout=subprocess.DEVNULL)


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"PRO-09A image acceptance FAILED: {exc}", file=sys.stderr)
        sys.exit(1)
