"""Push this preview branch, wait for its exact GitHub Actions run, download the result.

Run from the developer's Windows terminal when the agent cannot reach GitHub.
Uses the existing Git credential helper; credentials stay in memory and are not logged.
No releases are published. Only the macos-arm64-preview branch is pushed.
"""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.request
from urllib.parse import urlparse
import zipfile

REPOSITORY = 'pe4orin89/screenshots'
BRANCH = 'macos-arm64-preview'
WORKFLOW = 'macos-arm64-preview.yml'


class SafeRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, message, headers, newurl):
        if urlparse(newurl).scheme != 'https':
            raise RuntimeError('Refusing a non-HTTPS download redirect.')
        redirected = super().redirect_request(request, fp, code, message, headers, newurl)
        if redirected is not None:
            redirected.remove_header('Authorization')
        return redirected


def git(root, *args):
    result = subprocess.run(['git', '-C', str(root), *args], capture_output=True, text=True, encoding='utf-8')
    if result.returncode:
        raise RuntimeError('Git failed. Run git status / git push in this checkout for details.')
    return result.stdout.strip()


def github_token(root):
    result = subprocess.run(['git', '-C', str(root), 'credential', 'fill'],
                            input=f'protocol=https\nhost=github.com\npath={REPOSITORY}.git\n\n',
                            capture_output=True, text=True, encoding='utf-8')
    if result.returncode:
        raise RuntimeError('GitHub authentication is unavailable. Sign in using git push, then run this command again.')
    values = dict(line.split('=', 1) for line in result.stdout.splitlines() if '=' in line)
    token = values.get('password')
    if not token:
        raise RuntimeError('The Git credential helper did not return GitHub authentication.')
    return token


class GitHub:
    def __init__(self, token):
        self.token = token
        self.opener = urllib.request.build_opener(SafeRedirect())

    def open(self, path):
        request = urllib.request.Request('https://api.github.com/repos/' + REPOSITORY + path,
                                         headers={'Accept': 'application/vnd.github+json',
                                                  'User-Agent': 'Screenshots-preview-builder',
                                                  'X-GitHub-Api-Version': '2022-11-28'})
        # Unredirected headers are excluded from urllib's redirected requests as well.
        request.add_unredirected_header('Authorization', 'Bearer ' + self.token)
        return self.opener.open(request, timeout=60)

    def json(self, path):
        with self.open(path) as response:
            return json.load(response)

    def download(self, path, output):
        temporary = output.with_name(output.name + '.part')
        try:
            with self.open(path) as response, temporary.open('wb') as file:
                total = 0
                while chunk := response.read(1024 * 1024):
                    total += len(chunk)
                    if total > 1024 * 1024 * 1024:
                        raise RuntimeError('Download exceeds the expected build artifact size.')
                    file.write(chunk)
            temporary.replace(output)
        finally:
            if temporary.exists():
                temporary.unlink()


def extract_artifact(archive, output):
    with zipfile.ZipFile(archive) as bundle:
        if sum(entry.file_size for entry in bundle.infolist()) > 1024 * 1024 * 1024:
            raise ValueError('Build artifact is too large.')
        for entry in bundle.infolist():
            if entry.is_dir():
                continue
            target = output / entry.filename
            if not target.resolve().is_relative_to(output.resolve()) or '\\' in entry.filename:
                raise ValueError('Unsafe artifact filename.')
            target.parent.mkdir(parents=True, exist_ok=True)
            with bundle.open(entry) as source, target.open('wb') as destination:
                shutil.copyfileobj(source, destination)
    sums = output / 'SHA256SUMS.txt'
    if not sums.is_file():
        raise ValueError('The build artifact is missing SHA256SUMS.txt.')
    verified = set()
    for line in sums.read_text(encoding='utf-8').splitlines():
        expected, name = line.split(None, 1)
        if len(expected) != 64 or any(c not in '0123456789abcdefABCDEF' for c in expected):
            raise ValueError('Invalid SHA-256 checksum in the build artifact.')
        file = output / name.strip()
        if not file.resolve().is_relative_to(output.resolve()) or not file.is_file():
            raise ValueError('A checksummed build file is missing.')
        with file.open('rb') as stream:
            actual = hashlib.file_digest(stream, 'sha256').hexdigest()
        if actual.lower() != expected.lower():
            raise ValueError('Build checksum mismatch: ' + file.name)
        verified.add(file.resolve())
    images = list(output.glob('*.dmg'))
    if len(images) != 1:
        raise ValueError('Expected one DMG in the successful build artifact.')
    if images[0].resolve() not in verified:
        raise ValueError('The DMG has no verified checksum.')
    return images[0]


def main():
    root = Path(__file__).resolve().parents[2]
    if git(root, 'branch', '--show-current') != BRANCH:
        raise RuntimeError('Use the isolated macos-arm64-preview checkout.')
    origin = git(root, 'remote', 'get-url', 'origin')
    if origin not in [f'https://github.com/{REPOSITORY}.git', f'https://github.com/{REPOSITORY}', f'git@github.com:{REPOSITORY}.git']:
        raise RuntimeError('The origin is not the Screenshots GitHub repository.')
    if git(root, 'status', '--porcelain'):
        raise RuntimeError('The checkout has uncommitted changes. Finish the fix before running the build.')
    revision = git(root, 'rev-parse', 'HEAD')
    output = root / 'artifacts/macos-ci' / revision[:12]
    output.mkdir(parents=True, exist_ok=True)
    print('Pushing Apple Silicon preview ' + revision[:12], flush=True)
    push = subprocess.run(['git', '-C', str(root), 'push', '-u', 'origin', f'HEAD:refs/heads/{BRANCH}'])
    if push.returncode:
        raise RuntimeError('Push failed; no build was requested.')
    api = GitHub(github_token(root))
    deadline = time.monotonic() + 45 * 60
    previous = None
    while time.monotonic() < deadline:
        runs = api.json(f'/actions/workflows/{WORKFLOW}/runs?branch={BRANCH}&per_page=20')['workflow_runs']
        run = next((item for item in runs if item['head_sha'] == revision), None)
        if run is None:
            time.sleep(15)
            continue
        state = {'run_id': run['id'], 'revision': revision, 'status': run['status'],
                 'conclusion': run.get('conclusion'), 'url': run['html_url']}
        (output / 'status.json').write_text(json.dumps(state, indent=2) + '\n', encoding='utf-8')
        if state != previous:
            print(run['html_url'] + '  ' + run['status'] + '  ' + (run.get('conclusion') or ''), flush=True)
            previous = state
        if run['status'] != 'completed':
            time.sleep(20)
            continue
        if run.get('conclusion') != 'success':
            logs = output / 'github-run-logs.zip'
            api.download(f'/actions/runs/{run["id"]}/logs', logs)
            print('Build failed. Full log archive: ' + str(logs), flush=True)
            return 1
        artifacts = api.json(f'/actions/runs/{run["id"]}/artifacts')['artifacts']
        artifact = next((item for item in artifacts if item['name'].startswith('Screenshots-') and item['name'].endswith('-macOS-arm64') and not item['expired']), None)
        if artifact is None:
            raise RuntimeError('The run succeeded but its macOS package artifact was not found.')
        archive = output / 'github-artifact.zip'
        api.download(f'/actions/artifacts/{artifact["id"]}/zip', archive)
        dmg = extract_artifact(archive, output)
        print('DMG downloaded and checksums verified:\n' + str(dmg), flush=True)
        return 0
    raise TimeoutError('The build is still pending. Check GitHub Actions and run this command again later.')


def run_builds(watch=False, keep_watching=False):
    root = Path(__file__).resolve().parents[2]
    while True:
        revision = git(root, 'rev-parse', 'HEAD')
        result = main()
        if not watch or (result == 0 and not keep_watching):
            return result
        print('Waiting for a new committed fix on macos-arm64-preview. Leave this terminal open for visual review; Ctrl+C stops watching.', flush=True)
        while git(root, 'rev-parse', 'HEAD') == revision:
            if git(root, 'branch', '--show-current') != BRANCH:
                raise RuntimeError('Preview branch changed; watcher stopped.')
            time.sleep(5)


if __name__ == '__main__':
    try:
        sys.exit(run_builds('--watch' in sys.argv[1:], '--keep-watching' in sys.argv[1:]))
    except KeyboardInterrupt:
        print('Stopped. Downloaded files and logs have been kept.')
        sys.exit(130)
    except urllib.error.HTTPError as error:
        # Do not print redirected URLs or request headers: they may carry download credentials.
        print(f'GitHub download/API request failed (HTTP {error.code}).', file=sys.stderr)
        sys.exit(1)
    except Exception as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
