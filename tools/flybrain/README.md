# Fly Brain Plays

A fruit fly's brain drives your gorilla. In the menu: **Experimental → Fly Brain Plays**.
It only plays in private rooms, or when you're not in a room. In a public lobby it pauses.

## How it works

1. **Eyes.** The mod splits the world around your gorilla into 8 slices, like a fly's all-round vision. For each slice it measures:
   - how big the nearest relevant player looks;
   - how fast they're growing ("looming", the fly's *something is about to hit me* signal);
   - how close the nearest wall is.
2. **Brain.** A brain turns that into walk, turn and jump.
3. **Body.** The mod plays those commands as gorilla movement: it steers your speed, jumps on escape, and on PC can optionally turn your view.

**Goal** decides who matters:

| Goal | What it reacts to |
|---|---|
| Own mind (default) | It decides by itself, see below. |
| Run | Taggers are threats to escape. |
| Chase | Untagged players are targets to fixate on. |
| Auto | Picks Run or Chase from whether you're tagged. |

**Own mind** gives the fly three drives that rise and fall. The menu's **Mind** line shows them, plus what it's doing and who it's going for.
- **Fear** rises when a tagger comes close or something looms.
- **Curiosity** builds up while nothing is happening.
- **Energy** drains while it walks and especially flies, and comes back while it rests.

Every few seconds, or straight away when scared, it decides what to do:

| Decision | When | What it does |
|---|---|---|
| Wander | Nothing else is pulling at it | Walks around with random turns. |
| Go say hi | Curiosity is full | Picks a player (closer ones more often), walks or flies over, hangs around them for a few seconds, then loses interest. |
| Hunt | It's tagged | Goes after the closest player who isn't tagged yet. |
| Flee | Fear takes over | Runs from taggers. If it's very scared, it takes off and flies away. |
| Rest | Energy is low | Stops until it has recovered. |

**Flying:** with **Can fly** on, it takes off to reach someone more than about 9 m away or up high, flies straight at them, and lands when it gets close or runs out of energy.

Whichever brain is in control still does the steering and the escape jump. The drives only choose who it looks at and whether it walks, flies or rests.

## The three brains

| Brain (menu) | What moves you | Hand-made parts |
|---|---|---|
| **Real fly brain only (connectome)**, the default | The FlyWire connectome alone | None in the decisions. The game only feeds its eyes and plays its descending neurons as movement |
| **Real fly brain + gorilla helpers** | The connectome, with the extras on top | Mind/goal, path finding, climbing, swinging, flying, bump avoidance, `--tonic-forward` baseline walking, wall reflex; built-in reflexes while the program is silent |
| **Built-in reflexes (hand-made, no program)** | A small hand-written imitation of looming escape, turning away and object fixation | All of it |

**Real fly brain only:**
- Every player is just something its eyes see: growing things drive the LPLC2 looming detectors, small things drive the LC10a object detectors.
- DNa02 steers, DNp09 walks forward, MDN walks back, and DNp01 (the giant fiber) jumps.
- The mod adds no goal, mind, path, walls, flying, climbing or baseline walking.
- If the program doesn't answer, the gorilla stands still rather than falling back to the reflexes.

**Starting the program:** with **Start the brain program for me** on (default), the mod runs `python flybrain.py --mode connectome` in its own window when the fly needs it, and closes it when you turn the fly off.

> **Note:** Fly Brain uses **Python** (3.x) and opens it in a **cmd** window titled "Nonsense Fly Brain (Python)". Keep that window open while the fly plays. If Python fails, the window stays open with the error. It tries `python` first, then the `py -3` launcher. It finds the script through `BepInEx\plugins\flybrain.path` (a text file holding this folder's path), `BepInEx\plugins\flybrain\` or `<game>\flybrain\`.

By hand:

```
python flybrain.py                  # connectome (default)
python flybrain.py --mode reflex    # hand-made reflexes over the link (tests the connection)
```

### The real fly brain (connectome mode)

This runs every neuron of the adult fruit fly brain from the FlyWire connectome (about 140,000 neurons) as a spiking network. It uses the model and parameters of Shiu et al., *A Drosophila computational brain model reveals sensorimotor processing*, Nature 2024.

1. **Install packages:** `pip install -r requirements.txt`. Use a Python version that has wheels for pandas, pyarrow and scipy; if your newest Python doesn't, use an older 3.x.
2. **Get the connectome:** download the model data from the paper's repository, github.com/philshiu/Drosophila_brain_model (folder `data`): `Completeness_783.csv` and `Connectivity_783.parquet`. Pass that folder with `--data`, or copy the files to `tools\flybrain\data`.
3. **Pick the neurons.** `neurons.json` lists which fly cell types the senses drive and which ones move you:
   - **Inputs:** LPLC2 looming detectors and LC10a object detectors.
   - **Outputs:**

     | Cell type | What it does | Gorilla movement |
     |---|---|---|
     | DNp01 | Giant fiber escape | Jump |
     | DNa02 | Steering | Turn left or right |
     | DNp09 (P9) | Forward walking | Walk forward |
     | MDN | Backward walking | Walk backward |

   These are starting suggestions; check them on codex.flywire.ai. To fill in the neuron IDs, download a cell type table from FlyWire / Codex (it needs `root_id` and a cell type column; a `side` column splits left from right) and run:
   ```
   python flybrain.py fill --annotations <table.csv>
   ```
4. **Run** `python flybrain.py --mode connectome`. Each second it prints the output neurons' firing rates and how long a brain step took.

On this PC, the data is already in `tools\flybrain\data`:
- `Completeness_783.csv` and `Connectivity_783.parquet` come from the model repository.
- `neuron_annotations.tsv` comes from github.com/flyconnectome/flywire_annotations.
- `neurons.json` has been filled in.

The data folder isn't in git, so on another PC download those three files again.

### What the real brain does (measured)

The whole brain loads in about 2 s: 138,639 neurons and 15.1 million connections. These are the brain's own responses; nothing in this list is programmed:

| Situation | What fires (rates printed by the program) | Result in the game |
|---|---|---|
| A tagger looms on the left | Giant fiber escape neurons (DNp01) at ~140 Hz, right steering neuron (DNa02) at ~50 Hz | Jumps and turns away, to the right |
| A tagger looms on the right | The mirror image | Jumps and turns left |
| Chasing a target on the left | Left steering neuron at ~40–70 Hz | Turns toward the target |
| Chasing a target on the right | Almost nothing | Barely turns: in this model the right-side LC10a pursuit neurons barely reach the steering neurons |

The forward (P9) and backward (MDN) neurons stay nearly silent. With helpers, walking comes from `--tonic-forward` and the mind; with the real brain only, the fly mostly turns and jumps in place, because that is what the model does.

**Speed** (this PC, `--dt 0.5`), against 33 ms of game time per frame:
- about 8 ms per frame while calm;
- 20–50 ms while busy;
- after a scare, activity keeps echoing through the network for a while, at about 50 ms per frame (bounded, not growing).

So the busy brain runs up to about 1.5× slower than real time; `--dt 1.0` roughly halves the cost.

### Honest notes

- **Speed:** the program simulates 33 ms of brain time for every game frame, using 0.5 ms steps (the paper uses 0.1 ms; `--dt 0.1` is more faithful but slower). If one step takes longer than a frame, the fly reacts late but still works, because the mod always uses its newest answer.
- **No urge to walk:** the model has no drive to walk on its own. With helpers, `--tonic-forward` (default 0.3) adds a baseline walk; the real-brain-only mode never adds it.
- **Walls** aren't fly vision. With helpers, a simple bump reflex steers away from them; the real-brain-only mode has none.
- **Still not 100% fly:** two things the fly brain can't supply. First, the eyes are 8 directions of "how big / how fast growing", not real fly vision. Second, firing rates become gorilla speed through fixed scales (40 Hz = full turn, 50 Hz = full walk, more than 10 Hz giant fiber = jump).
- **No guarantee:** the chosen input neurons may not strongly drive the chosen output neurons in this model. Watch the printed firing rates, and try other cell types in `neurons.json`.
- **It still won't play well:** this is a fly. Expect fly behaviour, not good Gorilla Tag.

## Link details

The mod and the program talk over UDP on 127.0.0.1 only:
- The program listens on 47811 by default (the **Program port** setting).
- The mod answers from the next port up.
- Messages are plain `key=value;` text: the mod sends `size`, `loom` and `wall` (8 values each), `chase` and `ground`; the program answers `forward`, `turn`, `jump` and `info`.
