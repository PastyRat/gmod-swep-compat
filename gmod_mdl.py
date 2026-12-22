"""
Reads the sound events of a Source .mdl (studiohdr v44-v49) at package time, so the game can play a
view model's reload/draw/fire sounds itself. In GMod those sounds are animation events (AE_CL_PLAYSOUND,
event 5004) inside the model's sequences; the s&box Source mount plays the clips but not these sounds.

    sequence_sounds(data) -> [(sequence name, duration in seconds, [(cycle 0..1, sound name), ...]), ...]

Only sequences that have at least one sound event are returned. Malformed files return [].
"""

import struct

STUDIO_SEQ_SIZE = 212
STUDIO_EVENT_SIZE = 80
STUDIO_ANIMDESC_SIZE = 100
NEW_EVENT_STYLE = 1 << 10
SOUND_EVENTS = {5004, 1004}                                   # AE_CL_PLAYSOUND, SCRIPT_EVENT_SOUND
SOUND_EVENT_NAMES = {"AE_CL_PLAYSOUND", "AE_SV_PLAYSOUND", "CL_EVENT_SOUND", "SCRIPT_EVENT_SOUND"}


def _cstr(data, at, limit=256):
    if at < 0 or at >= len(data):
        return ""
    end = data.find(b"\0", at, at + limit)
    return data[at:end if end >= 0 else at + limit].decode("latin-1")


def sequence_sounds(data):
    try:
        return _sequence_sounds(data)
    except (struct.error, ValueError, IndexError):
        return []


def _sequence_sounds(data):
    if len(data) < 408 or data[:4] != b"IDST":
        return []
    version = struct.unpack_from("<i", data, 4)[0]
    if not 44 <= version <= 49:
        return []
    num_anim, anim_index, num_seq, seq_index = struct.unpack_from("<iiii", data, 180)
    if not (0 <= num_seq <= 4096 and 0 <= num_anim <= 8192):
        return []
    out = []
    for i in range(num_seq):
        base = seq_index + i * STUDIO_SEQ_SIZE
        if base + STUDIO_SEQ_SIZE > len(data):
            break
        label = _cstr(data, base + struct.unpack_from("<i", data, base + 4)[0])
        num_events, event_index = struct.unpack_from("<ii", data, base + 24)
        if num_events <= 0 or num_events > 256:
            continue
        sounds = []
        for k in range(num_events):
            eb = base + event_index + k * STUDIO_EVENT_SIZE
            if eb + STUDIO_EVENT_SIZE > len(data):
                break
            cycle, event, etype = struct.unpack_from("<fii", data, eb)
            options = _cstr(data, eb + 12, 64)
            name = ""
            if etype & NEW_EVENT_STYLE:
                name = _cstr(data, eb + struct.unpack_from("<i", data, eb + 76)[0])
            if (event in SOUND_EVENTS or name in SOUND_EVENT_NAMES) and options.strip():
                sounds.append((max(0.0, min(1.0, cycle)), options.strip()))
        if not sounds:
            continue
        out.append((label, _duration(data, base, num_anim, anim_index), sounds))
    return out


def has_all_sequences(data):
    """True if every sequence of the model is in this file (none come from an included .mdl)."""
    try:
        return (len(data) >= 408 and data[:4] == b"IDST" and 44 <= struct.unpack_from("<i", data, 4)[0] <= 49
                and struct.unpack_from("<i", data, 336)[0] == 0)
    except struct.error:
        return False


def sequence_acts(data, every=False):
    """Every sequence with an activity: [(sequence name, activity name, duration in seconds), ...].
    GMod's SendWeaponAnim( ACT_* ) picks a sequence by activity; the mount only plays clips by name.
    With every=True also the sequences without an activity, whose activity is then "-"."""
    try:
        if len(data) < 408 or data[:4] != b"IDST" or not 44 <= struct.unpack_from("<i", data, 4)[0] <= 49:
            return []
        num_anim, anim_index, num_seq, seq_index = struct.unpack_from("<iiii", data, 180)
        if not (0 <= num_seq <= 4096 and 0 <= num_anim <= 8192):
            return []
        out = []
        for i in range(num_seq):
            base = seq_index + i * STUDIO_SEQ_SIZE
            if base + STUDIO_SEQ_SIZE > len(data):
                break
            label = _cstr(data, base + struct.unpack_from("<i", data, base + 4)[0])
            act = _cstr(data, base + struct.unpack_from("<i", data, base + 8)[0])
            if not act.startswith("ACT_"):
                act = "-" if every else ""
            if label and act and "\t" not in label:
                out.append((label, act.upper(), _duration(data, base, num_anim, anim_index)))
        return out
    except (struct.error, ValueError, IndexError):
        return []


def _duration(data, seq_base, num_anim, anim_index):
    """Length of a sequence from its first animation: (frames - 1) / fps, or 1 s when unknown."""
    anim_list = seq_base + struct.unpack_from("<i", data, seq_base + 60)[0]
    first = struct.unpack_from("<h", data, anim_list)[0]
    if not 0 <= first < num_anim:
        return 1.0
    ab = anim_index + first * STUDIO_ANIMDESC_SIZE
    fps, _flags, frames = struct.unpack_from("<fii", data, ab + 8)
    if fps <= 0 or frames <= 1:
        return 1.0
    return (frames - 1) / fps


def events_text(models, acts=None, complete=()):
    """The vm_events.txt the game reads: per model an 'M <path>' line, then 'S <sequence> <duration>
    <cycle>=<sound>;...' lines and 'Q <sequence> <ACT_NAME> <duration>' lines (from sequence_acts).
    A 'C' line says the Q lines of a model (one of those in complete) are all the sequences it has.
    Tabs separate fields; sound names never contain tabs or ';'."""
    acts = acts or {}
    lines = []
    for path in sorted(set(models) | set(acts)):
        seqs = models.get(path) or []
        qs = acts.get(path) or []
        if not seqs and not qs:
            continue
        lines.append(f"M\t{path}")
        if path in complete and qs:
            lines.append("C")
        for label, act, duration in qs:
            lines.append(f"Q\t{label.lower()}\t{act}\t{duration:.3f}")
        for label, duration, sounds in seqs:
            ev = ";".join(f"{c:.3f}={s}" for c, s in sounds if "\t" not in s and ";" not in s and "=" not in s)
            if ev:
                lines.append(f"S\t{label.lower()}\t{duration:.3f}\t{ev}")
    return "\n".join(lines) + "\n" if lines else ""
