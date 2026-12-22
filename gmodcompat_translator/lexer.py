"""
GLua lexer: Lua 5.1 plus the LuaJIT and Garry's Mod additions.

GMod additions: `!=` (same as `~=`), `!` (not), `&&` (and), `||` (or), `//` line comments,
`/* */` block comments and the `continue` keyword.
LuaJIT additions: `goto` and `::label::`, `\\x` `\\z` `\\u{...}` string escapes, hex floats and
the LL/ULL integer suffixes (read as plain numbers).

Source text must be decoded as latin-1 so each character is one byte (see __init__).
"""

import re

KEYWORDS = frozenset("""
and break do else elseif end false for function goto if in local nil not or repeat return then
true until while continue
""".split())

# GMod spellings mapped to the Lua operator they mean.
ALIASES = {"!=": "~=", "!": "not", "&&": "and", "||": "or"}

# Longest first, so "..." wins over ".." and "." and so on.
SYMBOLS = sorted("""
... .. == ~= != <= >= :: && || + - * / % ^ # < > = ( ) { } [ ] ; : , . !
""".split(), key=len, reverse=True)

_NAME = re.compile(r"[A-Za-z_\x80-\xff][A-Za-z0-9_\x80-\xff]*")
# Like Lua's own lexer: digits, letters, dots, and a sign right after an exponent letter.
_NUMBER = re.compile(r"(?:0[xX](?:[0-9a-fA-F]*\.?[0-9a-fA-F]*)(?:[pP][+-]?[0-9]+)?|"
                     r"(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?)[A-Za-z0-9_]*")
_SPACE = re.compile(r"[ \t\f\v]+")
_LONG_OPEN = re.compile(r"\[(=*)\[")
# Lua accepts \n, \r, \r\n and \n\r as one line break each (old Mac files use bare \r).
_NEWLINE = re.compile(r"\r\n|\n\r|\n|\r")
_LINE_END = re.compile(r"[\r\n]")


class LuaSyntaxError(Exception):
    def __init__(self, message, line, chunk=None):
        super().__init__(f"{chunk or '?'}:{line}: {message}")
        self.message = message
        self.line = line
        self.chunk = chunk


class Token:
    __slots__ = ("kind", "value", "line")

    def __init__(self, kind, value, line):
        self.kind = kind      # "name", "number", "string", "keyword", "op", "eof"
        self.value = value
        self.line = line

    def __repr__(self):
        return f"Token({self.kind}, {self.value!r}, line {self.line})"


def _parse_number(text, line, chunk):
    raw = text
    low = text.lower()
    # LuaJIT 64-bit integer suffixes: treat the value as an ordinary number.
    for suffix in ("ull", "ll"):
        if low.endswith(suffix):
            low = low[:-len(suffix)]
            break
    try:
        if low.startswith("0x"):
            body = low[2:]
            if "." in body or "p" in body:
                return float.fromhex(low)
            return float(int(body, 16))
        return float(low)
    except (ValueError, OverflowError):
        raise LuaSyntaxError(f"malformed number near '{raw}'", line, chunk)


class Lexer:
    def __init__(self, source, chunk="?"):
        # A UTF-8 byte-order mark (three latin-1 characters, since sources are read byte for
        # byte) is skipped, as GMod does.
        if source.startswith("\xef\xbb\xbf"):
            source = source[3:]
        elif source.startswith("\N{ZERO WIDTH NO-BREAK SPACE}"):
            source = source[1:]
        # A shebang line is skipped, as Lua does.
        if source.startswith("#"):
            nl = source.find("\n")
            source = "" if nl < 0 else source[nl:]
        self.src = source
        self.pos = 0
        self.line = 1
        self.chunk = chunk

    def error(self, message, line=None):
        raise LuaSyntaxError(message, line or self.line, self.chunk)

    # -- helpers -------------------------------------------------------------------------------

    def _count_lines(self, start, end):
        self.line += len(_NEWLINE.findall(self.src, start, end))

    def _skip_to_line_end(self):
        m = _LINE_END.search(self.src, self.pos)
        self.pos = len(self.src) if m is None else m.start()

    def _long_bracket(self, start):
        """At a long bracket opener at `start`. Returns (content, end_pos) or None if not one."""
        m = _LONG_OPEN.match(self.src, start)
        if not m:
            return None
        level = m.group(1)
        close = "]" + level + "]"
        body_start = m.end()
        end = self.src.find(close, body_start)
        if end < 0:
            self.error("unfinished long string or comment")
        content = self.src[body_start:end]
        # A newline right after the opener is not part of the string.
        if content.startswith("\r\n"):
            content = content[2:]
        elif content.startswith("\n\r"):
            content = content[2:]
        elif content[:1] in ("\n", "\r"):
            content = content[1:]
        return content, end + len(close)

    def _skip_space_and_comments(self):
        src = self.src
        n = len(src)
        while self.pos < n:
            c = src[self.pos]
            if c == "\n" or c == "\r":
                self.pos = _NEWLINE.match(src, self.pos).end()
                self.line += 1
            elif c in " \t\f\v":
                self.pos = _SPACE.match(src, self.pos).end()
            elif src.startswith("--", self.pos):
                long = self._long_bracket(self.pos + 2) if src.startswith("[", self.pos + 2) else None
                if long is not None:
                    start = self.pos
                    self.pos = long[1]
                    self._count_lines(start, self.pos)
                else:
                    self._skip_to_line_end()
            elif src.startswith("//", self.pos):
                self._skip_to_line_end()
            elif src.startswith("/*", self.pos):
                end = src.find("*/", self.pos + 2)
                if end < 0:
                    self.error("unfinished /* comment")
                start = self.pos
                self.pos = end + 2
                self._count_lines(start, self.pos)
            else:
                return

    def _string(self, quote):
        src = self.src
        n = len(src)
        start_line = self.line
        self.pos += 1
        out = []
        while True:
            if self.pos >= n:
                self.error("unfinished string", start_line)
            c = src[self.pos]
            if c == quote:
                self.pos += 1
                return "".join(out)
            if c == "\n" or c == "\r":
                self.error("unfinished string", start_line)
            if c != "\\":
                # Copy a run of plain characters at once.
                j = self.pos + 1
                while j < n and src[j] not in (quote, "\\", "\n", "\r"):
                    j += 1
                out.append(src[self.pos:j])
                self.pos = j
                continue
            # Escape sequence.
            self.pos += 1
            if self.pos >= n:
                self.error("unfinished string", start_line)
            e = src[self.pos]
            simple = {"n": "\n", "t": "\t", "r": "\r", "a": "\a", "b": "\b", "f": "\f", "v": "\v",
                      "\\": "\\", '"': '"', "'": "'"}
            if e in simple:
                out.append(simple[e])
                self.pos += 1
            elif e == "\n" or e == "\r":
                # Backslash-newline is a newline in the string.
                out.append("\n")
                self.line += 1
                self.pos = _NEWLINE.match(src, self.pos).end()
            elif e.isdigit():
                m = re.match(r"[0-9]{1,3}", src[self.pos:self.pos + 3])
                value = int(m.group(0))
                if value > 255:
                    self.error("decimal escape too large")
                out.append(chr(value))
                self.pos += len(m.group(0))
            elif e == "x":
                hx = src[self.pos + 1:self.pos + 3]
                if not re.fullmatch(r"[0-9a-fA-F]{2}", hx):
                    self.error("hexadecimal digit expected")
                out.append(chr(int(hx, 16)))
                self.pos += 3
            elif e == "z":
                # Skip the escape and all whitespace after it, newlines included.
                self.pos += 1
                while self.pos < n and src[self.pos] in " \t\r\n\f\v":
                    if src[self.pos] in "\r\n":
                        self.pos = _NEWLINE.match(src, self.pos).end()
                        self.line += 1
                    else:
                        self.pos += 1
            elif e == "u":
                m = re.match(r"u\{([0-9a-fA-F]+)\}", src[self.pos:self.pos + 12])
                if not m:
                    self.error("missing '{' or '}' in \\u{xxxx}")
                cp = int(m.group(1), 16)
                if cp > 0x10FFFF:
                    self.error("UTF-8 value too large")
                # The string holds bytes, so store the UTF-8 encoding byte by byte.
                out.append(chr(cp).encode("utf-8", "surrogatepass").decode("latin-1"))
                self.pos += len(m.group(0))
            else:
                # Lua 5.1 (and LuaJIT) keep the character after an unknown escape.
                out.append(e)
                self.pos += 1

    # -- main ----------------------------------------------------------------------------------

    def tokens(self):
        """Returns the whole token list, ending with an "eof" token."""
        src = self.src
        n = len(src)
        out = []
        append = out.append
        while True:
            self._skip_space_and_comments()
            if self.pos >= n:
                append(Token("eof", None, self.line))
                return out
            c = src[self.pos]
            line = self.line

            m = _NAME.match(src, self.pos)
            if m:
                word = m.group(0)
                self.pos = m.end()
                if word in KEYWORDS:
                    append(Token("keyword", word, line))
                else:
                    append(Token("name", word, line))
                continue

            if c.isdigit() or (c == "." and self.pos + 1 < n and src[self.pos + 1].isdigit()):
                m = _NUMBER.match(src, self.pos)
                text = m.group(0)
                # A trailing dot pair like "1..x" is a number then concat in Lua; the regex
                # takes at most one dot in the integer part, so "1." then ".x" -- fix that case.
                if text.endswith(".") and src.startswith("..", self.pos + len(text) - 1):
                    text = text[:-1]
                self.pos += len(text)
                append(Token("number", _parse_number(text, line, self.chunk), line))
                continue

            if c == '"' or c == "'":
                append(Token("string", self._string(c), line))
                continue

            if c == "[":
                long = self._long_bracket(self.pos)
                if long is not None:
                    start = self.pos
                    self.pos = long[1]
                    self._count_lines(start, self.pos)
                    append(Token("string", long[0], line))
                    continue

            for sym in SYMBOLS:
                if src.startswith(sym, self.pos):
                    self.pos += len(sym)
                    value = ALIASES.get(sym, sym)
                    kind = "keyword" if value in ("not", "and", "or") else "op"
                    append(Token(kind, value, line))
                    break
            else:
                self.error(f"unexpected symbol near '{c}'")


def tokenize(source, chunk="?"):
    return Lexer(source, chunk).tokens()
