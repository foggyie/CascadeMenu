"""Fly Brain Plays: the brain side.

Runs next to Gorilla Tag. The Nonsense mod "Fly Brain Plays" (Experimental tab,
Brain = "Fly brain program") sends what the gorilla sees about 30 times a
second over UDP on 127.0.0.1, and this program answers with walk / turn / jump.

Two brains:

  reflex      Hand-made fly reflexes (looming escape, turning away, object
              fixation). No downloads, no extra packages. Good for testing.

  connectome  The whole fruit fly brain: every neuron and synapse of the
              FlyWire connectome as a leaky integrate-and-fire network, the
              model published by Shiu et al. (Nature, 2024). The gorilla's
              "eyes" drive the fly's visual neurons (looming detectors, small
              object detectors) as Poisson spike trains; the spikes of the
              fly's descending neurons (steering, forward walking, the giant
              fiber escape) are read back as movement. See README.md for the
              data files and neurons.json.

Usage:
  python flybrain.py                       # reflex brain
  python flybrain.py --mode connectome --data path\\to\\Drosophila_brain_model\\data
  python flybrain.py fill --annotations types.csv   # fill neurons.json root ids

Only listens on 127.0.0.1; nothing is sent anywhere else.
"""

import argparse
import json
import math
import os
import socket
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
SECTORS = 8


# ---------------------------------------------------------------------------
# Messages
# ---------------------------------------------------------------------------

def parse_senses(text):
    """'t=1.2;chase=0;ground=1;size=..8;loom=..8;wall=..8' -> dict."""
    out = {"chase": False, "ground": True,
           "size": [0.0] * SECTORS, "loom": [0.0] * SECTORS, "wall": [0.0] * SECTORS}
    for part in text.split(";"):
        if "=" not in part:
            continue
        key, value = part.split("=", 1)
        if key in ("size", "loom", "wall"):
            values = []
            for v in value.split(","):
                try:
                    values.append(float(v))
                except ValueError:
                    values.append(0.0)
            out[key] = (values + [0.0] * SECTORS)[:SECTORS]
        elif key in ("chase", "ground", "fly"):
            out[key] = value == "1"
        elif key == "mind":
            out[key] = value.replace("_", " ")
        elif key == "walls":
            out[key] = value
    return out


def is_pure(senses):
    """The game asked for the real brain only: no added walking, no wall reflex."""
    return senses.get("mind") == "pure"


def answer(forward, turn, jump, info):
    info = info.replace(";", ",")
    return "forward=%.3f;turn=%.3f;jump=%d;info=%s" % (forward, turn, 1 if jump else 0, info)


def halves(values):
    """Left and right halves of the all-round eye (sector 0 = front, clockwise)."""
    right = values[1] + values[2] + values[3] + 0.5 * (values[0] + values[4])
    left = values[5] + values[6] + values[7] + 0.5 * (values[0] + values[4])
    return left, right


def avoid_walls(senses, forward, turn):
    """Walls are not fly vision; a simple bump reflex on top of either brain."""
    wall = senses["wall"]
    if wall[0] > 0.6:
        turn = 1.0 if wall[1] + wall[2] < wall[6] + wall[7] else -1.0
        forward = min(forward, 0.25)
    return forward, turn


# ---------------------------------------------------------------------------
# Reflex brain
# ---------------------------------------------------------------------------

class ReflexBrain:
    name = "reflex"

    def step(self, s):
        if is_pure(s):
            # This brain is hand-made: it refuses to stand in for the real one.
            return 0.0, 0.0, False, "reflex brain can't run pure mode: start with --mode connectome"
        size, loom = s["size"], s["loom"]
        loom_all = sum(loom)
        if not s["chase"]:
            left, right = halves([a + b for a, b in zip(size, loom)])
            turn = max(-1.0, min(1.0, (left - right) * 2.0))
            if size[0] > 0.05 or loom[0] > 0.05:
                turn = 1.0 if left >= right else -1.0
            forward = min(1.0, 0.35 + max(size) * 3.0 + loom_all)
            jump = loom_all > 0.55
            info = "escape jump!" if jump else ("looming: turning away" if loom_all > 0.05 else "wandering")
        else:
            best = max(range(SECTORS), key=lambda i: size[i])
            if size[best] < 0.02:
                turn, forward, jump, info = 0.35, 0.5, False, "searching"
            else:
                angle = best * 45 if best <= 4 else (best - 8) * 45
                turn = max(-1.0, min(1.0, angle / 90.0))
                forward = 1.0 if abs(angle) <= 45 else 0.3
                jump = size[best] > 0.35 and best == 0
                info = "fixating sector %d" % best
        if s.get("walls") != "game":
            forward, turn = avoid_walls(s, forward, turn)
        return forward, turn, jump, "reflex: " + info


# ---------------------------------------------------------------------------
# Connectome brain (Shiu et al. 2024 leaky integrate-and-fire model)
# ---------------------------------------------------------------------------

class ConnectomeBrain:
    """Whole-brain LIF network on the FlyWire connectome.

    Parameters follow Shiu et al. 2024 (Drosophila_brain_model): resting and
    reset potential -52 mV, threshold -45 mV, membrane time constant 20 ms,
    synaptic time constant 5 ms, refractory period 2.2 ms, 1.8 ms synaptic
    delay, 0.275 mV per synapse (sign from the neurotransmitter), Poisson
    input spikes worth 250 synapses.
    """

    name = "connectome"

    V_REST = -52.0
    V_RESET = -52.0
    V_TH = -45.0
    TAU_M = 20.0
    TAU_SYN = 5.0
    T_REF = 2.2
    DELAY = 1.8
    W_SYN = 0.275
    F_POISSON = 250.0
    MAX_RATE = 150.0     # Hz for a fully "on" sense

    def __init__(self, data_dir, neurons_file, dt, window, tonic_forward):
        import numpy as np
        import pandas as pd
        from scipy import sparse

        self.np = np
        self.dt = dt
        self.window = window
        self.tonic_forward = tonic_forward

        comp_path = self._find(data_dir, ["Completeness_783.csv", "Completeness_630_final.csv"])
        con_path = self._find(data_dir, ["Connectivity_783.parquet", "Connectivity_630_final.parquet"])
        print("Loading neurons:  ", comp_path)
        comp = pd.read_csv(comp_path, index_col=0)
        self.root_ids = np.asarray(comp.index, dtype=np.int64)
        self.index_of = {int(r): i for i, r in enumerate(self.root_ids)}
        n = len(self.root_ids)
        print("Loading synapses: ", con_path)
        con = pd.read_parquet(con_path)
        if "Presynaptic_Index" in con.columns:
            pre = con["Presynaptic_Index"].to_numpy()
            post = con["Postsynaptic_Index"].to_numpy()
        else:
            pre = con["Presynaptic_ID"].map(self.index_of).to_numpy()
            post = con["Postsynaptic_ID"].map(self.index_of).to_numpy()
        if "Excitatory x Connectivity" in con.columns:
            signed = con["Excitatory x Connectivity"].to_numpy(dtype=np.float32)
        else:
            signed = (con["Excitatory"] * con["Connectivity"]).to_numpy(dtype=np.float32)
        # Columns = presynaptic neuron, so one spike adds one column.
        self.w = sparse.csc_matrix((signed * self.W_SYN, (post, pre)), shape=(n, n), dtype=np.float32)
        print("Brain: %d neurons, %d connections" % (n, self.w.nnz))

        with open(neurons_file, "r", encoding="utf-8") as f:
            spec = json.load(f)
        self.inputs = self._groups(spec.get("inputs", {}))
        self.outputs = self._groups(spec.get("outputs", {}))
        for kind, groups in (("input", self.inputs), ("output", self.outputs)):
            for name, idx in groups.items():
                print("  %-6s %-14s %d neurons" % (kind, name, len(idx)))
        if not any(len(v) for v in self.inputs.values()) or not any(len(v) for v in self.outputs.values()):
            raise SystemExit("neurons.json has no root ids yet: run 'python flybrain.py fill --annotations ...' first (see README.md)")

        self.v = np.full(n, self.V_REST, dtype=np.float32)
        self.g = np.zeros(n, dtype=np.float32)
        # As in the paper: neurons that get the Poisson input have no refractory period.
        self.t_ref = np.full(n, self.T_REF, dtype=np.float32)
        for idx in self.inputs.values():
            self.t_ref[idx] = 0.0
        self.n = n
        self.delay_steps = max(1, int(round(self.DELAY / dt)))
        self.queue = [np.zeros(0, dtype=np.int64) for _ in range(self.delay_steps)]
        self.qpos = 0
        # Refractory neurons: the spikes of the last T_REF ms (inputs excluded).
        self.ref_steps = max(1, int(round(self.T_REF / dt)))
        self.recent = [np.zeros(0, dtype=np.int64) for _ in range(self.ref_steps)]
        self.rpos = 0
        self.no_ref = self.t_ref <= 0
        # The synapse table as raw arrays: a spike adds its column directly.
        self.indptr = self.w.indptr.astype(np.int64)
        self.indices = self.w.indices
        self.data = self.w.data
        self.out_mask = {}
        for name, idx in self.outputs.items():
            mask = np.zeros(n, dtype=bool)
            mask[idx] = True
            self.out_mask[name] = mask
        self.rng = np.random.default_rng()
        self.smoothed = {name: 0.0 for name in self.outputs}

    def _deliver(self, spikes):
        """Adds every synapse of the neurons that spiked to their targets' g."""
        np = self.np
        starts = self.indptr[spikes]
        lengths = self.indptr[spikes + 1] - starts
        total = int(lengths.sum())
        if total == 0:
            return
        # Positions of all their synapses in the table, without a Python loop.
        offsets = np.repeat(starts - (np.cumsum(lengths) - lengths), lengths) + np.arange(total)
        # Only the few thousand targets change (repeats add up).
        np.add.at(self.g, self.indices[offsets], self.data[offsets])

    @staticmethod
    def _find(folder, names):
        for name in names:
            path = os.path.join(folder, name)
            if os.path.exists(path):
                return path
        raise SystemExit("Missing %s in %s (see README.md)" % (" or ".join(names), folder))

    def _groups(self, spec):
        np = self.np
        out = {}
        for name, entry in spec.items():
            ids = [self.index_of[int(r)] for r in entry.get("root_ids", []) if int(r) in self.index_of]
            out[name] = np.asarray(ids, dtype=np.int64)
        return out

    def _drive(self, s):
        """Senses (0..1) -> Poisson rate (Hz) for each input group."""
        size, loom = s["size"], s["loom"]
        loom_l, loom_r = halves(loom)
        size_l, size_r = halves(size)
        rates = {}
        if is_pure(s):
            # Pure: no goal from the game. Every player is just something the
            # fly's eyes see: growing things drive the looming detectors
            # (LPLC2), small things drive the small-object detectors (LC10a).
            # What the brain does with that is up to its own wiring.
            rates["loom_left"] = min(1.0, loom_l)
            rates["loom_right"] = min(1.0, loom_r)
            rates["object_left"] = min(1.0, size_l * 3.0)
            rates["object_right"] = min(1.0, size_r * 3.0)
        elif not s["chase"]:
            rates["loom_left"] = min(1.0, loom_l * 2.0 + size_l)
            rates["loom_right"] = min(1.0, loom_r * 2.0 + size_r)
        else:
            rates["object_left"] = min(1.0, size_l * 3.0)
            rates["object_right"] = min(1.0, size_r * 3.0)
            # Something big and close still looms.
            rates["loom_left"] = min(1.0, loom_l)
            rates["loom_right"] = min(1.0, loom_r)
        return {k: v * self.MAX_RATE for k, v in rates.items()}

    def step(self, s):
        np = self.np
        dt = self.dt
        steps = max(1, int(round(self.window / dt)))
        rates = self._drive(s)
        counts = {name: 0 for name in self.outputs}
        k_m = np.float32(1.0 - math.exp(-dt / self.TAU_M))
        decay_g = np.float32(math.exp(-dt / self.TAU_SYN))
        poisson_w = np.float32(self.F_POISSON * self.W_SYN)
        v, g = self.v, self.g
        scratch = np.empty_like(v)

        for _ in range(steps):
            # Spikes that left 1.8 ms ago arrive now.
            arriving = self.queue[self.qpos]
            if arriving.size:
                self._deliver(arriving)
            # Poisson input onto the sensory neurons.
            for name, rate in rates.items():
                idx = self.inputs.get(name)
                if idx is None or idx.size == 0 or rate <= 0:
                    continue
                hits = self.rng.random(idx.size) < rate * dt / 1000.0
                if hits.any():
                    g[idx[hits]] += poisson_w
            # v and g are frozen while refractory (the paper's "unless refractory"):
            # remember the few refractory neurons and put them back after the update.
            frozen = np.concatenate(self.recent) if self.ref_steps > 1 else self.recent[0]
            if frozen.size:
                v_frozen, g_frozen = v[frozen], g[frozen]
            # Membrane: dv/dt = (V_rest - v + g) / tau_m ; dg/dt = -g / tau_syn  (in place, all neurons)
            np.add(g, self.V_REST, out=scratch)
            scratch -= v
            scratch *= k_m
            v += scratch
            g *= decay_g
            if frozen.size:
                v[frozen], g[frozen] = v_frozen, g_frozen
            spiking = np.flatnonzero(v > self.V_TH)
            if spiking.size:
                # Reset: v = v_rst; g = 0
                v[spiking] = self.V_RESET
                g[spiking] = 0.0
                for name, mask in self.out_mask.items():
                    counts[name] += int(mask[spiking].sum())
            self.recent[self.rpos] = spiking[~self.no_ref[spiking]] if spiking.size else spiking
            self.rpos = (self.rpos + 1) % self.ref_steps
            self.queue[self.qpos] = spiking
            self.qpos = (self.qpos + 1) % self.delay_steps

        # Spike counts -> mean firing rate per neuron (Hz), smoothed a little.
        seconds = steps * dt / 1000.0
        hz = {}
        for name, idx in self.outputs.items():
            rate = counts[name] / max(1, idx.size) / seconds
            self.smoothed[name] = 0.6 * self.smoothed[name] + 0.4 * rate
            hz[name] = self.smoothed[name]

        pure = is_pure(s)
        # Descending neurons -> body: DNa02 right minus left steers, DNp09
        # walks forward, MDN (moonwalker) walks backward, DNp01 (giant fiber)
        # fires the escape jump. Only the scale (Hz per full speed) is ours.
        turn = (hz.get("turn_right", 0.0) - hz.get("turn_left", 0.0)) / 40.0
        tonic = 0.0 if pure else self.tonic_forward
        forward = tonic + hz.get("forward", 0.0) / 50.0 - hz.get("backward", 0.0) / 50.0
        # Pure: any real giant-fiber burst jumps. Helpers: only a strong one, so it
        # doesn't hop at every flicker while running (hops slow a gorilla down).
        jump = hz.get("escape", 0.0) > (10.0 if pure else 35.0)
        forward = max(-1.0, min(1.0, forward))
        turn = max(-1.0, min(1.0, turn))
        # The game steers around walls itself when it says so (walls=game):
        # two wall reflexes fighting each other made it turn back and forth.
        if not pure and s.get("walls") != "game":
            forward, turn = avoid_walls(s, forward, turn)
        info = ("pure connectome: " if pure else "connectome: ") + " ".join("%s %.0fHz" % (k, v) for k, v in hz.items())
        return forward, turn, jump, info


# ---------------------------------------------------------------------------
# neurons.json helper
# ---------------------------------------------------------------------------

def fill(neurons_file, annotation_files):
    """Fill root_ids in neurons.json from FlyWire cell type annotation tables."""
    import pandas as pd

    tables = []
    for path in annotation_files:
        sep = "\t" if path.endswith((".tsv", ".tsv.gz")) else ","
        tables.append(pd.read_csv(path, sep=sep, low_memory=False))
    table = tables[0]
    for extra in tables[1:]:
        if "root_id" in extra.columns:
            table = table.merge(extra, on="root_id", how="outer", suffixes=("", "_2"))
    if "root_id" not in table.columns:
        raise SystemExit("The annotation table needs a root_id column")
    type_cols = [c for c in ("cell_type", "primary_type", "hemibrain_type", "type") if c in table.columns]
    if not type_cols:
        raise SystemExit("The annotation table needs a cell_type / primary_type / hemibrain_type column")
    side_col = next((c for c in ("side", "soma_side", "hemisphere") if c in table.columns), None)

    with open(neurons_file, "r", encoding="utf-8") as f:
        spec = json.load(f)
    for section in ("inputs", "outputs"):
        for name, entry in spec.get(section, {}).items():
            wanted = set(entry.get("cell_types", []))
            mask = table[type_cols].isin(wanted).any(axis=1)
            side = entry.get("side")
            if side and side_col:
                mask &= table[side_col].astype(str).str.lower().str.startswith(side[0].lower())
            ids = sorted({int(r) for r in table.loc[mask, "root_id"].dropna()})
            entry["root_ids"] = ids
            note = "" if side_col or not side else " (no side column: both sides taken)"
            print("%-7s %-14s %-24s %d neurons%s" % (section[:-1], name, ",".join(sorted(wanted)), len(ids), note))
    with open(neurons_file, "w", encoding="utf-8") as f:
        json.dump(spec, f, indent=2)
    print("Saved", neurons_file)


# ---------------------------------------------------------------------------
# Main loop
# ---------------------------------------------------------------------------

def serve(brain, port):
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind(("127.0.0.1", port))
    sock.settimeout(0.5)
    print("Fly brain (%s) listening on 127.0.0.1:%d. Turn on 'Fly Brain Plays' in a private room." % (brain.name, port))
    last_print = 0.0
    while True:
        try:
            data, sender = sock.recvfrom(4096)
        except socket.timeout:
            continue
        except ConnectionResetError:
            continue
        # Drop stale frames: only the newest senses matter.
        sock.setblocking(False)
        try:
            while True:
                data, sender = sock.recvfrom(4096)
        except (BlockingIOError, ConnectionResetError, OSError):
            pass
        sock.settimeout(0.5)

        if sender[0] != "127.0.0.1":
            continue
        senses = parse_senses(data.decode("utf-8", "replace"))
        started = time.perf_counter()
        forward, turn, jump, info = brain.step(senses)
        took = (time.perf_counter() - started) * 1000.0
        sock.sendto(answer(forward, turn, jump, info).encode("utf-8"), sender)

        now = time.time()
        if now - last_print > 1.0:
            last_print = now
            mind = senses.get("mind", "")
            flying = " (flying)" if senses.get("fly") else ""
            print("[%s%s] %s | fwd %+.2f turn %+.2f jump %d | %.0f ms" % (mind, flying, info, forward, turn, jump, took))


def main():
    parser = argparse.ArgumentParser(description="Fly brain for Nonsense's 'Fly Brain Plays'")
    sub = parser.add_subparsers(dest="command")
    fill_cmd = sub.add_parser("fill", help="fill neurons.json root ids from FlyWire annotation tables")
    fill_cmd.add_argument("--annotations", nargs="+", required=True)
    fill_cmd.add_argument("--neurons", default=os.path.join(HERE, "neurons.json"))

    parser.add_argument("--mode", choices=["reflex", "connectome"], default="connectome")
    parser.add_argument("--port", type=int, default=47811)
    parser.add_argument("--data", default=os.path.join(HERE, "data"), help="folder with Completeness_783.csv and Connectivity_783.parquet")
    parser.add_argument("--neurons", default=os.path.join(HERE, "neurons.json"))
    parser.add_argument("--dt", type=float, default=0.5, help="simulation step in ms (the paper uses 0.1)")
    parser.add_argument("--window", type=float, default=33.0, help="brain time simulated per game frame, ms")
    parser.add_argument("--tonic-forward", type=float, default=0.3,
                        help="baseline walking added in helper mode only (never in pure mode): the model has no spontaneous walking drive")
    args = parser.parse_args()

    if args.command == "fill":
        fill(args.neurons, args.annotations)
        return
    if args.mode == "connectome":
        brain = ConnectomeBrain(args.data, args.neurons, args.dt, args.window, args.tonic_forward)
    else:
        brain = ReflexBrain()
    try:
        serve(brain, args.port)
    except KeyboardInterrupt:
        print("bye")


if __name__ == "__main__":
    sys.exit(main())
