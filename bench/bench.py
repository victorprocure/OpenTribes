#!/usr/bin/env python3
"""Runs the fixed benchmark scenarios of the client and server and reports frame and tick times.

    bench.py run --game DIR [--bin out] [--runs 3] [--scenario NAME]... [--save results.json]
    bench.py compare BEFORE.json AFTER.json

Each scenario runs --runs times on the published Release build in --bin. The programs write one line per frame
(OT_PERF_FRAMES): the frame time in ms and the bytes allocated during it. The report gives, per run and pooled over
the runs, the frame count, average, p50, p95, p99 and maximum in ms, and the average allocation per frame.

Scenarios (bench/README.md):
  client-demo     the client plays a demo headless (offscreen video, no audio, no vsync); the frames from 3 s after
                  the scene is built, for 25 s
  server-bots     the dedicated server on Broadside with 8 AI players running between waypoints, on the virtual
                  clock (32 ms per frame, no sleep); 120 s of game time, the first 5 s left out
  server-clients  the dedicated server on Broadside in real time with 4 headless clients that spawn, run, turn, jet
                  and fire for 40 s; the frames that ran a tick, the first 8 s left out
"""
import argparse
import json
import math
import os
import platform
import re
import shutil
import signal
import socket
import statistics
import subprocess
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)


# ---------------------------------------------------------------- frame files

def read_frames(path, marker=None):
    """The (ms, bytes) frames of a frame file, only those after the line '# MARKER' when a marker is given."""
    frames, seen = [], marker is None
    with open(path) as f:
        for line in f:
            if line.startswith('#'):
                if marker is not None and line[1:].strip() == marker:
                    seen = True
                    frames = []
                continue
            if seen:
                ms, alloc = line.split()
                frames.append((float(ms), int(alloc)))
    return frames


def window_by_time(frames, skip_s, take_s):
    """The frames from skip_s seconds of frame time on, for take_s seconds (all the rest when take_s is 0)."""
    out, t = [], 0.0
    for ms, b in frames:
        if t >= skip_s * 1000 and (take_s == 0 or t < (skip_s + take_s) * 1000):
            out.append((ms, b))
        t += ms
    return out


def pct(sorted_ms, p):
    return sorted_ms[min(len(sorted_ms) - 1, int(len(sorted_ms) * p))]


def stats(frames):
    ms = sorted(f[0] for f in frames)
    n = len(ms)
    if n == 0:
        return {'frames': 0}
    return {'frames': n, 'avg': sum(ms) / n, 'p50': pct(ms, 0.50), 'p95': pct(ms, 0.95), 'p99': pct(ms, 0.99),
            'max': ms[-1], 'alloc_kb': sum(f[1] for f in frames) / n / 1024}


# ---------------------------------------------------------------- roots

def client_root(work, game):
    root = os.path.join(work, 'client')
    for d in ('config', 'temp', 'recordings'):
        os.makedirs(os.path.join(root, d), exist_ok=True)
    os.symlink(os.path.join(game, 'base'), os.path.join(root, 'base'))
    shutil.copy(os.path.join(game, 'console.cs'), root)
    return root


def server_root(work, game):
    root = os.path.join(work, 'server')
    os.makedirs(os.path.join(root, 'config'))
    os.makedirs(os.path.join(root, 'temp'))
    shutil.copy(os.path.join(game, 'console.cs'), root)
    cfg = os.path.join(game, 'config')
    if os.path.isdir(cfg):
        for f in os.listdir(cfg):
            if f.endswith('.cs'):
                shutil.copy(os.path.join(cfg, f), os.path.join(root, 'config', f))
    os.symlink(os.path.join(game, 'base'), os.path.join(root, 'base'))
    with open(os.path.join(root, 'config', 'bench.cs'), 'w') as f:
        f.write('$Server::timeLimit = 0;\n$Server::warmupTime = 0;\n$Server::MaxPlayers = 16;\n')
    return root


def find_demo(game, name):
    for d in ('Recordings', 'recordings', os.path.join('base', 'Recordings'), os.path.join('base', 'recordings')):
        p = os.path.join(game, d, name)
        if os.path.exists(p):
            return p
    raise SystemExit('bench: demo %s not found under %s' % (name, game))


def free_port():
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as s:
        s.bind(('127.0.0.1', 0))
        return s.getsockname()[1]


def env_with(frames):
    env = dict(os.environ)
    env.pop('OT_PERF', None)
    env['OT_PERF_FRAMES'] = frames
    return env


# ---------------------------------------------------------------- scenarios

def run_client_demo(a, work):
    root = client_root(work, a.game)
    os.symlink(find_demo(a.game, a.demo), os.path.join(root, 'recordings', 'bench.rec'))
    script = os.path.join(work, 'in.txt')
    with open(script, 'w') as f:
        f.write('@2 eval playDemo("recordings/bench.rec");\n')
    frames = os.path.join(work, 'frames.txt')
    with open(os.path.join(work, 'client.out'), 'w') as out:
        subprocess.run([os.path.join(a.bin, 'tribes'), '--root', root, '--video-driver', 'offscreen', '--size', '1280x720',
                        '--windowed', '--no-audio', '--no-vsync', '--input', script, '--log', os.path.join(work, 'client.log'),
                        '--seconds', '40'], env=env_with(frames), stdout=out, stderr=subprocess.STDOUT, timeout=600, check=True)
    f = read_frames(frames, 'scene')
    if not f:
        raise SystemExit('bench: the demo scene was never built (%s)' % work)
    return window_by_time(f, 3, 25)


def bot_script(path, seconds):
    lines = ['@wait 3000']
    for i in range(8):
        a = i * math.pi / 4
        lines.append('AI::spawn(bot%d, larmor, "%.1f %.1f 200", "0 0 0");' % (i, -196 + 30 * math.cos(a), -193 + 30 * math.sin(a)))
    for i in range(8):
        a = i * math.pi / 4 + math.pi
        lines.append('AI::DirectiveWaypoint(bot%d, "%.1f %.1f 190", 99);' % (i, -196 + 120 * math.cos(a), -193 + 120 * math.sin(a)))
    for k in range(int(seconds) // 20):
        lines.append('@wait 20000')
        # send them back across the map so they keep running
        for i in range(8):
            a = i * math.pi / 4 + (0 if k % 2 else math.pi)
            lines.append('AI::DirectiveWaypoint(bot%d, "%.1f %.1f 190", 99);' % (i, -196 + 120 * math.cos(a), -193 + 120 * math.sin(a)))
    lines.append('echo("bench bots " @ AI::getCount());')
    with open(path, 'w') as f:
        f.write('\n'.join(lines) + '\n')


def run_server_bots(a, work):
    root = server_root(work, a.game)
    script = os.path.join(work, 'bots.txt')
    bot_script(script, 120)
    frames = os.path.join(work, 'frames.txt')
    with open(os.path.join(work, 'server.out'), 'w') as out:
        subprocess.run([os.path.join(a.bin, 'tribes-server'), '--root', root, '--virtual-time=32', '--frame-eval', script,
                        '--port', str(free_port()), '--', '+exec', 'bench.cs', '-dedicated', 'Broadside'],
                       env=env_with(frames), stdout=out, stderr=subprocess.STDOUT, timeout=600, check=True)
    with open(os.path.join(work, 'server.out')) as f:
        if 'bench bots 8' not in f.read():
            raise SystemExit('bench: the 8 bots did not spawn (%s)' % work)
    # one frame per 32 ms tick on the virtual clock
    return read_frames(frames)[5000 // 32:]


CLIENT_MOVES = """\
0 spawn=1
2 fwd=15 turn=0.03
6 jet=1
8 jet=0 left=15 fire=1
9 fire=0
12 fwd=0 left=0 right=15 turn=-0.03
16 jet=1 pitch=0.01
18 jet=0 back=15 fire=1 pitch=0
19 fire=0
24 back=0 fwd=15 turn=0.05
30 jet=1
33 jet=0 fire=1
34 fire=0
"""


def run_server_clients(a, work):
    root = server_root(work, a.game)
    moves = os.path.join(work, 'moves.txt')
    with open(moves, 'w') as f:
        f.write(CLIENT_MOVES)
    frames = os.path.join(work, 'frames.txt')
    port = free_port()
    out = open(os.path.join(work, 'server.out'), 'w')
    srv = subprocess.Popen([os.path.join(a.bin, 'tribes-server'), '--root', root, '--port', str(port), '--', '+exec', 'bench.cs',
                            '-dedicated', 'Broadside'], env=env_with(frames), stdout=out, stderr=subprocess.STDOUT)
    try:
        deadline = time.monotonic() + 120
        while not (m := re.search(r'dedicated server on UDP (\d+)', open(os.path.join(work, 'server.out')).read())):
            if srv.poll() is not None or time.monotonic() > deadline:
                raise SystemExit('bench: the server did not start (%s)' % work)
            time.sleep(0.2)
        port = int(m.group(1))  # the game prefs may override --port
        clients = [subprocess.Popen([os.path.join(a.bin, 'tribes-netclient'), '--connect', '127.0.0.1:%d' % port, '--name', 'bench%d' % i,
                                     '--seconds', '40', '--script', moves, '--dump', os.path.join(work, 'client%d.jsonl' % i)],
                                    stdout=subprocess.DEVNULL, stderr=open(os.path.join(work, 'client%d.err' % i), 'w'))
                   for i in range(4)]
        for c in clients:
            c.wait(timeout=180)
        for i in range(4):
            with open(os.path.join(work, 'client%d.err' % i)) as f:
                if 'timed out' in f.read():
                    raise SystemExit('bench: client %d could not connect (%s)' % (i, work))
    finally:
        srv.send_signal(signal.SIGINT)
        try:
            srv.wait(timeout=30)
        except subprocess.TimeoutExpired:
            srv.kill()
        out.close()
    # the frames that ran a tick, 32 ms apart in game time
    return read_frames(frames)[8000 // 32:]


SCENARIOS = {'client-demo': run_client_demo, 'server-bots': run_server_bots, 'server-clients': run_server_clients}


# ---------------------------------------------------------------- report

def machine():
    cpu = platform.processor()
    try:
        with open('/proc/cpuinfo') as f:
            cpu = next(line.split(':', 1)[1].strip() for line in f if line.startswith('model name'))
    except (OSError, StopIteration):
        pass
    def out(cmd):
        try:
            return subprocess.run(cmd, capture_output=True, text=True, cwd=REPO, check=False).stdout.strip()
        except OSError:
            return ''
    return {'cpu': cpu, 'cores': os.cpu_count(), 'os': platform.platform(), 'dotnet': out(['dotnet', '--version']),
            'commit': out(['git', 'rev-parse', '--short', 'HEAD']), 'dirty': bool(out(['git', 'status', '--porcelain', '--untracked-files=no'])),
            'date': time.strftime('%Y-%m-%d %H:%M')}


ROW = '{:<16} {:>4} {:>7} {:>8} {:>8} {:>8} {:>8} {:>9} {:>10}'


def print_table(results):
    print(ROW.format('scenario', 'run', 'frames', 'avg', 'p50', 'p95', 'p99', 'max', 'alloc KB'))
    for name, r in results.items():
        for i, s in enumerate(r['runs'] + [r['pooled']]):
            run = 'all' if i == len(r['runs']) else str(i + 1)
            if s['frames'] == 0:
                print(ROW.format(name, run, 0, '-', '-', '-', '-', '-', '-'))
                continue
            print(ROW.format(name, run, s['frames'], '%.3f' % s['avg'], '%.3f' % s['p50'], '%.3f' % s['p95'], '%.3f' % s['p99'],
                             '%.2f' % s['max'], '%.1f' % s['alloc_kb']))


def cmd_run(a):
    a.bin = os.path.abspath(a.bin)
    a.game = os.path.abspath(a.game)
    for p in ('tribes', 'tribes-server', 'tribes-netclient'):
        if not os.path.exists(os.path.join(a.bin, p)):
            raise SystemExit('bench: %s not in %s (dotnet publish OpenTribes.sln -c Release -o out)' % (p, a.bin))
    names = a.scenario or list(SCENARIOS)
    results = {}
    base = tempfile.mkdtemp(prefix='ot-bench-')
    for name in names:
        runs, pooled = [], []
        for i in range(a.runs):
            work = os.path.join(base, '%s-%d' % (name, i + 1))
            os.makedirs(work)
            f = SCENARIOS[name](a, work)
            runs.append(stats(f))
            pooled += f
            print('%s run %d: %d frames, avg %.3f ms' % (name, i + 1, len(f), runs[-1].get('avg', 0)), flush=True)
        results[name] = {'runs': runs, 'pooled': stats(pooled)}
    if not a.keep:
        shutil.rmtree(base, ignore_errors=True)
    else:
        print('work kept in', base)
    m = machine()
    print('\n%s, %d threads, %s, .NET SDK %s, commit %s%s, %s' % (m['cpu'], m['cores'], m['os'], m['dotnet'], m['commit'],
                                                                  ' (modified)' if m['dirty'] else '', m['date']))
    print_table(results)
    if a.save:
        with open(a.save, 'w') as f:
            json.dump({'machine': m, 'results': results}, f, indent=1)


def spread(runs, key):
    vals = [r[key] for r in runs if r['frames']]
    return (max(vals) - min(vals)) / statistics.mean(vals) * 100 if len(vals) > 1 else 0.0


def cmd_compare(a):
    with open(a.before) as f:
        before = json.load(f)
    with open(a.after) as f:
        after = json.load(f)
    print('before: commit %s, %s' % (before['machine']['commit'], before['machine']['date']))
    print('after:  commit %s, %s' % (after['machine']['commit'], after['machine']['date']))
    if before['machine']['cpu'] != after['machine']['cpu']:
        print('warning: different machines, the times do not compare')
    row = '{:<16} {:<8} {:>9} {:>9} {:>8} {:>8}'
    print(row.format('scenario', 'stat', 'before', 'after', 'change', 'noise'))
    for name in before['results']:
        if name not in after['results']:
            continue
        b, n = before['results'][name], after['results'][name]
        for key in ('avg', 'p95', 'p99', 'alloc_kb'):
            if not b['pooled']['frames'] or not n['pooled']['frames']:
                continue
            x, y = b['pooled'][key], n['pooled'][key]
            change = (y - x) / x * 100 if x else 0.0
            noise = max(spread(b['runs'], key), spread(n['runs'], key))
            mark = '  *' if abs(change) > noise and key != 'alloc_kb' else ''
            if key == 'alloc_kb' and abs(y - x) > 0.05:
                mark = '  *'
            print(row.format(name, key, '%.3f' % x, '%.3f' % y, '%+.1f%%' % change, '%.1f%%' % noise) + mark)
    print('* the change is larger than the spread between runs (time) or the allocation per frame changed')


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = p.add_subparsers(dest='cmd', required=True)
    r = sub.add_parser('run')
    r.add_argument('--game', required=True, help='the Tribes 1.11 directory that holds base/')
    r.add_argument('--bin', default=os.path.join(REPO, 'out'), help='the published Release build (default out/)')
    r.add_argument('--runs', type=int, default=3)
    r.add_argument('--scenario', action='append', choices=list(SCENARIOS))
    r.add_argument('--demo', default='Gallipoli.rec', help='the demo of client-demo, from the game Recordings folder')
    r.add_argument('--save', help='write the results as JSON for bench.py compare')
    r.add_argument('--keep', action='store_true', help='keep the work directories')
    c = sub.add_parser('compare')
    c.add_argument('before')
    c.add_argument('after')
    a = p.parse_args()
    (cmd_run if a.cmd == 'run' else cmd_compare)(a)


if __name__ == '__main__':
    sys.exit(main())
