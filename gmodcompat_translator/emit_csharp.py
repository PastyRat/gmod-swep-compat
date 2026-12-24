"""
C# emitter: turns a resolved GLua AST into one C# script file for Breen (`Game.Scripting.LoadFile`).

Rules that come from Breen (see PHASE0_RESULTS.md):
  * no lambdas or method-group delegates: every Lua function is its own sealed class deriving
    from LuaFunction, with captured variables passed to its constructor;
  * no structs or generics of our own; every Lua value is `object`;
  * runtime errors carry no line numbers, so each function keeps the current Lua line in `ln`
    and its catch block turns any exception into a Lua error at that line;
  * the file registers an *instance* (a LuaChunk subclass) from a top-level statement.

Everything the generated code calls is listed in RUNTIME_CONTRACT.md; the runtime (.csx) must
provide exactly that.

Value representation: nil = null, booleans = LuaOps.True / LuaOps.False (cached boxes), numbers =
boxed double (constants cached in a per-file static class), strings = C# string with one char per
byte, tables = LuaTable, functions = LuaFunction.
"""

import hashlib
import math
import re

from . import ast as A
from .numtypes import is_num, infer
from .scope import resolve

ARITH = {"+": "Add", "-": "Sub", "*": "Mul", "/": "Div", "%": "Mod", "^": "Pow"}
PART_WEIGHT = 800  # AST nodes per method of a big main chunk (see FunctionEmitter.body_parts)
MAX_DEPTH = 200     # Lua call depth before "stack overflow"; keep in step with LuaOps.MaxDepth
NUM_COMPARE = {"==": "==", "~=": "!=", "<": "<", "<=": "<=", ">": ">", ">=": ">="}
COMPARE = {"==": "Eq", "~=": "Neq", "<": "Lt", "<=": "Le", ">": "Gt", ">=": "Ge"}


class EmitError(Exception):
    pass


def cs_string(s):
    """A C# string literal for a Lua byte string (chars 0-255)."""
    out = ['"']
    for ch in s:
        o = ord(ch)
        if ch == '"':
            out.append('\\"')
        elif ch == "\\":
            out.append("\\\\")
        elif ch == "\n":
            out.append("\\n")
        elif ch == "\r":
            out.append("\\r")
        elif ch == "\t":
            out.append("\\t")
        elif o < 32 or o >= 127:
            out.append(f"\\u{o:04x}")
        else:
            out.append(ch)
    out.append('"')
    return "".join(out)


def cs_double(v):
    if math.isinf(v):
        # Not double.PositiveInfinity: Breen won't compile a method reading another type's const.
        return "( 1.0 / 0.0 )" if v > 0 else "( -1.0 / 0.0 )"
    if math.isnan(v):
        return "( 0.0 / 0.0 )"
    r = repr(v)
    return r + "d" if ("e" in r or "." in r) else r + ".0d"


_IDENT_OK = re.compile(r"[A-Za-z0-9_]")


def mangle(name):
    """Lua names may hold bytes >= 0x80; C# identifiers get only safe characters."""
    return "".join(c if _IDENT_OK.match(c) else f"_x{ord(c):02x}" for c in name)


def file_key(chunk_name):
    return hashlib.sha1(chunk_name.encode("utf-8")).hexdigest()[:12]


class Frame:
    """A C# loop the emitter opened. `passing` holds exit codes that break out through it."""
    __slots__ = ("id", "passing")

    def __init__(self, fid):
        self.id = fid
        self.passing = set()


class LuaLoop:
    """A Lua loop: where `break` and `continue` go."""
    __slots__ = ("break_frame", "continue_frame", "continue_action")

    def __init__(self, break_frame, continue_frame, continue_action):
        self.break_frame = break_frame
        self.continue_frame = continue_frame
        self.continue_action = continue_action


class Wrapper:
    """A one-shot loop around block statements start..end, for a forward or backward goto."""
    __slots__ = ("start", "end", "kind", "frame")

    def __init__(self, start, end, kind):
        self.start, self.end, self.kind, self.frame = start, end, kind, None


class GotoPlan:
    __slots__ = ("kind", "loop", "wrapper")

    def __init__(self, kind, loop=None, wrapper=None):
        self.kind, self.loop, self.wrapper = kind, loop, wrapper


# Members of a main chunk's class, for code that runs once (FunctionEmitter.run_once). In the class itself, so that
# packages don't need a newer runtime than the one that reads them.
SMALL_HELPERS = (
    "\tstatic LuaFunction Fn( object f ) => f is LuaFunction fn ? fn : LuaOps.Callable( f );\n"
    "\tobject G( string name ) => env.G.SlotFor( name ).Value ?? env.GlobalMiss( name );\n")


class FunctionEmitter:
    """Emits one Lua function (or the main chunk) as a C# class."""

    def __init__(self, file, info, node):
        self.file = file
        self.info = info
        self.node = node                       # None for the main chunk
        self.lines = []                        # body lines (without class wrapper)
        self.indent = 3
        self.temps = 0
        self.max_temps = 0
        self.last_line = None
        self.frames = []                       # open C# loops (Frame), innermost last
        self.frame_count = 0
        self.lua_loops = []                    # open Lua loops (LuaLoop), innermost last
        self.uses_ex = False                   # an exit crossed frames: needs `int ex`
        self.uses_rv = False                   # a return needs the `rv` temporary
        self.global_slots = {}                 # global name -> cached _G slot field (gs_N)
        self.sets_env = False                  # main chunk calls module(): globals move to the module table
        self.pattern_count = 0                 # unique names for C# pattern variables
        nparams = len(node.params) if node is not None else 0
        # Functions with up to 3 parameters and no `...` take them directly (Invoke0..3).
        self.fixed_arity = node is not None and not node.is_vararg and nparams <= 3
        self.nparams = nparams
        self.predeclared = set()               # repeat-body locals declared ahead of their statement
        self.uses_small = False                # calls the small helpers Fn / G (SMALL_HELPERS)
        self.parts = None                      # big main chunk: (lines, max_temps, uses_ex, uses_rv) per method
        self.part_locals = []                  # ... and its top-level locals, which are fields then

    # -- output helpers ------------------------------------------------------------------------

    def out(self, text):
        self.lines.append("\t" * self.indent + text)

    def set_line(self, line):
        if line != self.last_line and line is not None:
            self.out(f"ln = {line};")
            self.last_line = line

    @property
    def run_once(self):
        """Code of the main chunk outside loops runs once, so it is emitted small instead of fast: it is over a
        third of all generated code, and Breen's compile time on first run grows with the size."""
        return self.node is None and not self.lua_loops

    def temp(self):
        name = f"t{self.temps}"
        self.temps += 1
        self.max_temps = max(self.max_temps, self.temps)
        return name

    def var_name(self, v):
        return f"v_{mangle(v.name)}_{v.id}"

    def read_var(self, v):
        """The variable as an object expression (number locals are boxed)."""
        n = self.var_name(v)
        if v.captured:
            return f"{n}.V"
        if v.num:
            return f"(object){n}"
        return n

    def declare_var(self, v, init=None):
        """Declares a local. `init` is C# code of the variable's type (double for number
        locals, object otherwise); None means nil / 0."""
        n = self.var_name(v)
        if init is None:
            init = "0" if v.num else "null"
        if v in self.predeclared:
            # Declared earlier (repeat body with continue): this is the initialisation.
            if v.captured:
                self.out(f"{n} = new LuaCell( {init} );")
            else:
                self.out(f"{n} = {init};")
            return
        if v.captured:
            self.out(f"var {n} = new LuaCell( {init} );")
        elif v.num:
            self.out(f"double {n} = {init};")
        else:
            self.out(f"object {n} = {init};")

    def assign_var(self, v, value):
        """`value` is C# code of the variable's type (double for number locals)."""
        n = self.var_name(v)
        self.out(f"{n}.V = {value};" if v.captured else f"{n} = {value};")

    def value_for(self, v, e):
        """C# code for expression e as a value for variable v (typed for number locals)."""
        if v is not None and v.num and not v.captured:
            return self.num_expr(e)
        return self.expr(e)

    # -- expressions ---------------------------------------------------------------------------

    def expr(self, e):
        """C# expression (type object) for a single Lua value."""
        t = type(e)
        if t is A.Nil:
            return "null"
        if t is A.TrueExpr:
            return "LuaOps.True"
        if t is A.FalseExpr:
            return "LuaOps.False"
        if t is A.Number:
            return self.file.number_const(e.value)
        if t is A.String:
            return cs_string(e.value)
        if t is A.Vararg:
            self.check_vararg(e)
            return "LuaOps.At( va, 0 )"
        if t is A.Name:
            if e.var is None:
                name = cs_string(e.name)
                if self.run_once:
                    self.uses_small = True
                    return f"G( {name} )"
                return f"( ( {self.global_slot(e.name)} ??= env.G.SlotFor( {name} ) ).Value ?? env.GlobalMiss( {name} ) )"
            return self.read_var(e.var)
        if t is A.Index:
            if is_num(e.key):
                return f"LuaOps.IndexNum( {self.expr(e.obj)}, {self.num_expr(e.key)} )"
            if type(e.key) is A.String:
                return f"LuaOps.IndexStr( {self.expr(e.obj)}, {cs_string(e.key.value)} )"
            return f"LuaOps.Index( {self.expr(e.obj)}, {self.expr(e.key)} )"
        if t in (A.Call, A.MethodCall):
            return self.call(e)
        if t is A.Paren:
            return self.expr(e.expr)
        if t is A.Function:
            return self.closure(e)
        if t is A.Table:
            return self.table(e)
        if t in (A.UnOp, A.BinOp) and is_num(e):
            return f"(object){self.num_expr(e)}"
        if t is A.UnOp:
            if e.op == "not":
                return f"LuaOps.Bool( !{self.cond(e.operand)} )"
            if e.op == "-":
                return f"LuaOps.Neg( {self.expr(e.operand)} )"
            if e.op == "#":
                return f"LuaOps.Len( {self.expr(e.operand)} )"
        if t is A.BinOp:
            op = e.op
            if op in ARITH:
                if op in ("+", "-", "*", "/") and (is_num(e.left) or is_num(e.right)):
                    # One side is a known number: test the other inline and skip the helper call
                    # (~250 ns in Breen) when it is a number too.
                    if is_num(e.right):
                        tmp, pv = self.temp(), self.pattern_var("ad")
                        other, num = self.expr(e.left), self.num_expr(e.right)
                        return (f"( ( {tmp} = {other} ) is double {pv} ? (object)( {pv} {op} {num} ) : "
                                f"LuaOps.{ARITH[op]}( {tmp}, (object){num} ) )")
                    num = self.num_expr(e.left)
                    tmp, pv = self.temp(), self.pattern_var("ad")
                    other = self.expr(e.right)
                    return (f"( ( {tmp} = {other} ) is double {pv} ? (object)( {num} {op} {pv} ) : "
                            f"LuaOps.{ARITH[op]}( (object){num}, {tmp} ) )")
                return f"LuaOps.{ARITH[op]}( {self.expr(e.left)}, {self.expr(e.right)} )"
            if op in COMPARE:
                return f"LuaOps.Bool( {self.cond(e)} )"
            if op == "..":
                return f"LuaOps.Concat( {self.expr(e.left)}, {self.expr(e.right)} )"
            if op in ("and", "or"):
                # Short-circuit with the value kept: (Truthy(t = a) ? b : t) for `and`.
                tmp = self.temp()
                left = self.expr(e.left)
                right = self.expr(e.right)
                test = f"( ( {tmp} = {left} ) is not null && !( {tmp} is false ) )"
                if op == "and":
                    return f"( {test} ? {right} : {tmp} )"
                return f"( {test} ? {tmp} : {right} )"
        raise EmitError(f"line {e.line}: cannot emit expression {t.__name__}")

    def num_expr(self, e):
        """C# double expression for a number expression (is_num(e) must hold)."""
        t = type(e)
        if t is A.Number:
            return cs_double(e.value)
        if t is A.Name:
            return self.var_name(e.var)
        if t is A.Paren:
            return self.num_expr(e.expr)
        if t is A.UnOp:
            return f"( -{self.num_expr(e.operand)} )"
        if t is A.BinOp:
            a, b = self.num_expr(e.left), self.num_expr(e.right)
            if e.op == "%":
                return f"LuaOps.ModNum( {a}, {b} )"
            if e.op == "^":
                return f"Math.Pow( {a}, {b} )"
            return f"( {a} {e.op} {b} )"
        raise EmitError(f"line {e.line}: not a number expression")

    def global_slot(self, name):
        field = self.global_slots.get(name)
        if field is None:
            field = f"gs_{len(self.global_slots)}"
            self.global_slots[name] = field
        return field

    def pattern_var(self, prefix):
        self.pattern_count += 1
        return f"{prefix}{self.pattern_count}"

    def truthy(self, code, simple=False):
        """C# bool for Lua truthiness of an object expression, inline (no call): not nil, not false.
        A non-simple expression is evaluated once, into a temporary."""
        if simple:
            return f"( {code} is not null && !( {code} is false ) )"
        tmp = self.temp()
        return f"( ( {tmp} = {code} ) is not null && !( {tmp} is false ) )"

    def call(self, e):
        """C# expression for a call: its FIRST result (see LuaFunction's calling convention).
        The function dispatch is inline (a cross-file helper call costs ~200 ns in Breen):
        ( ( t = f ) is LuaFunction fn ? fn : LuaOps.Callable( t ) ).Invoke1( a )."""
        fixed = not (e.args and A.is_multi(e.args[-1]))
        if type(e) is A.Call:
            if self.run_once:
                self.uses_small = True
                target = f"Fn( {self.expr(e.func)} )"
            else:
                tmp, pv = self.temp(), self.pattern_var("cf")
                target = f"( ( {tmp} = {self.expr(e.func)} ) is LuaFunction {pv} ? {pv} : LuaOps.Callable( {tmp} ) )"
            if fixed and len(e.args) <= 3:
                if not e.args:
                    return f"{target}.Invoke0()"
                return f"{target}.Invoke{len(e.args)}( " + ", ".join(self.expr(a) for a in e.args) + " )"
            return f"{target}.InvokeN( {self.args(e.args)} )"
        tmp = self.temp()
        target = f"LuaOps.MethodTarget( {tmp} = {self.expr(e.obj)}, {cs_string(e.method)} )"
        if fixed and len(e.args) <= 2:
            return f"{target}.Invoke{len(e.args) + 1}( " + ", ".join([tmp] + [self.expr(a) for a in e.args]) + " )"
        if fixed:
            return f"{target}.InvokeN( new object[] {{ " + ", ".join([tmp] + [self.expr(a) for a in e.args]) + " } )"
        return f"{target}.InvokeN( LuaOps.Append( new object[] {{ {tmp} }}, {self.args(e.args)} ) )"

    def check_vararg(self, e):
        if not self.info.has_vararg:
            raise EmitError(f"line {e.line}: cannot use '...' outside a vararg function")

    def cond(self, e):
        """C# bool expression for a Lua value used as a condition."""
        t = type(e)
        if t is A.TrueExpr:
            return "true"
        if t in (A.FalseExpr, A.Nil):
            return "false"
        if t is A.BinOp:
            if e.op in COMPARE:
                if is_num(e.left) and is_num(e.right):
                    return f"( {self.num_expr(e.left)} {NUM_COMPARE[e.op]} {self.num_expr(e.right)} )"
                if e.op in ("==", "~=") and (type(e.left) is A.Nil or type(e.right) is A.Nil):
                    # Only nil equals nil (no metamethod is asked for it).
                    other = self.expr(e.left if type(e.right) is A.Nil else e.right)
                    return f"( ( {other} ) {'is' if e.op == '==' else 'is not'} null )"
                return f"LuaOps.{COMPARE[e.op]}( {self.expr(e.left)}, {self.expr(e.right)} )"
            if e.op == "and":
                return f"( {self.cond(e.left)} && {self.cond(e.right)} )"
            if e.op == "or":
                return f"( {self.cond(e.left)} || {self.cond(e.right)} )"
        if t is A.UnOp and e.op == "not":
            return f"!{self.cond(e.operand)}"
        if t is A.Paren:
            return self.cond(e.expr)
        if is_num(e):
            return "true"          # numbers are always true (and number expressions have no side effects)
        if t is A.Name and e.var is not None:
            return self.truthy(self.read_var(e.var), simple=True)
        return self.truthy(self.expr(e))

    def multi(self, e):
        """C# expression (type object[]) for every value of a call or `...`."""
        t = type(e)
        if t is A.Vararg:
            self.check_vararg(e)
            return "va"
        if t in (A.Call, A.MethodCall):
            return f"LuaOps.All( {self.call(e)} )"
        return f"new object[] {{ {self.expr(e)} }}"

    def args(self, exprs):
        """C# object[] for an argument or value list, expanding a final call or `...`."""
        if not exprs:
            return "LuaOps.Empty"
        if A.is_multi(exprs[-1]):
            if len(exprs) == 1:
                return self.multi(exprs[0])
            head = ", ".join(self.expr(x) for x in exprs[:-1])
            return f"LuaOps.Append( new object[] {{ {head} }}, {self.multi(exprs[-1])} )"
        return "new object[] { " + ", ".join(self.expr(x) for x in exprs) + " }"

    def table(self, e):
        if not e.items:
            return "new LuaTable()"
        positional, keyed = [], []
        last_multi = None
        for i, item in enumerate(e.items):
            if item.key is None:
                if i == len(e.items) - 1 and A.is_multi(item.value):
                    last_multi = item.value
                else:
                    positional.append(self.expr(item.value))
            else:
                keyed.append(self.expr(item.key))
                keyed.append(self.expr(item.value))
        pos = "new object[] { " + ", ".join(positional) + " }" if positional else "null"
        kv = "new object[] { " + ", ".join(keyed) + " }" if keyed else "null"
        if last_multi is not None:
            return f"LuaTable.Build( {pos}, {kv}, {self.multi(last_multi)} )"
        return f"LuaTable.Build( {pos}, {kv}, null )"

    def closure(self, fn):
        info = fn.info
        cls = self.file.emit_function(info, fn)
        ups = "".join(f", {self.var_name(v)}" for v in info.upvalues)
        return f"new {cls}( env{ups} )"

    # -- control flow --------------------------------------------------------------------------
    #
    # Breen has no `goto` and no `do { } while`, so all control flow is built from `while (true)`,
    # `for`, `break` and `continue`:
    #   * every C# loop the emitter opens is a Frame (Lua loops, and synthetic wrappers);
    #   * Lua `break`/`continue` and Lua `goto` become an "exit" to a frame with break or continue;
    #   * an exit to the innermost frame is a plain break/continue; an exit further out sets
    #     `ex` to a code and breaks, and code after each frame passes it on or acts on it;
    #   * a forward goto wraps the statements from the goto's statement up to the label in a
    #     one-shot `while (true) { ...; break; }` and breaks out of it; a backward goto wraps the
    #     statements after the label and continues it; `goto continue` (label at the end of a
    #     loop body) is the loop's continue.

    def push_frame(self):
        f = Frame(self.frame_count)
        self.frame_count += 1
        self.frames.append(f)
        return f

    def pop_frame(self):
        """Closes the C# loop of the top frame: call right after its closing brace. Emits the
        hand-off of exit codes that passed through it."""
        f = self.frames.pop()
        if not f.passing:
            return
        parent = self.frames[-1] if self.frames else None
        handled = [c for c in sorted(f.passing) if parent is not None and c // 2 == parent.id]
        further = [c for c in sorted(f.passing) if c not in handled]
        self.out("if ( ex != 0 )")
        self.out("{")
        self.indent += 1
        for c in handled:
            self.out(f"if ( ex == {c} ) {{ ex = 0; {'continue' if c % 2 else 'break'}; }}")
        if further:
            if parent is None:
                raise EmitError("internal: exit escaped the function")
            parent.passing.update(further)
            self.out("break;")
        self.indent -= 1
        self.out("}")

    def exit(self, frame, action):
        """Emits a jump that breaks or continues `frame`, from anywhere inside it."""
        if frame is self.frames[-1]:
            self.out(f"{action};")
            return
        code = frame.id * 2 + (1 if action == "continue" else 0)
        self.uses_ex = True
        self.out(f"ex = {code}; break;")
        self.frames[-1].passing.add(code)

    def stat(self, s):
        t = type(s)
        if t is not A.Label:
            self.set_line(s.line)
        if t is A.Local:
            self.local(s)
        elif t is A.Assign:
            self.assign(s)
        elif t is A.CallStat:
            self.out(f"{self.call(s.call)};")
            c = s.call
            if (self.node is None and type(c) is A.Call and type(c.func) is A.Name and c.func.var is None
                    and c.func.name == "module"):
                # module( "name", ... ) is setfenv( 1, M ): from here on this chunk's globals (and those
                # of functions it creates) live in the module table. Cached _G slots must be dropped.
                self.sets_env = True
                self.out("env = LuaOps.ModuleEnv( env );")
                for f in self.global_slots.values():
                    self.out(f"{f} = null;")
        elif t is A.Do:
            self.out("{")
            self.indent += 1
            self.block(s.block)
            self.indent -= 1
            self.out("}")
        elif t is A.While:
            frame = self.push_frame()
            self.out(f"while ( {self.cond(s.cond)} )")
            self.lua_loops.append(LuaLoop(frame, frame, "continue"))
            self.braced(s.block, self.lua_loops[-1])
            self.lua_loops.pop()
            self.pop_frame()
        elif t is A.Repeat:
            self.repeat(s)
        elif t is A.If:
            for i, (test, block) in enumerate(zip(s.tests, s.blocks)):
                if i == 0:
                    self.out(f"if ( {self.cond(test)} )")
                else:
                    # Nothing may sit between `}` and `else`, so the line update rides in the test.
                    self.out(f"else if ( ( ln = {test.line} ) >= 0 && {self.cond(test)} )")
                self.braced(block)
            if s.orelse is not None:
                self.out("else")
                self.braced(s.orelse)
        elif t is A.NumFor:
            self.numfor(s)
        elif t is A.GenFor:
            self.genfor(s)
        elif t is A.FunctionStat:
            fn = self.closure(s.func)
            if type(s.target) is A.Name:
                self.store(s.target, fn)
            else:
                self.store(s.target, fn)
        elif t is A.LocalFunction:
            # Declare first, so the function can refer to itself.
            self.declare_var(s.var)
            self.assign_var(s.var, self.closure(s.func))
        elif t is A.Return:
            self.ret(s)
        elif t is A.Break:
            self.exit(self.lua_loops[-1].break_frame, "break")
        elif t is A.Continue:
            loop = self.lua_loops[-1]
            self.exit(loop.continue_frame, loop.continue_action)
        elif t is A.Goto:
            plan = s.plan
            if plan.kind == "loop-continue":
                self.exit(plan.loop.continue_frame, plan.loop.continue_action)
            else:
                self.exit(plan.wrapper.frame, "break" if plan.kind == "forward" else "continue")
        elif t is A.Label:
            pass
        else:
            raise EmitError(f"line {s.line}: cannot emit statement {t.__name__}")
        # Temporaries are reused statement by statement.
        self.temps = 0

    def braced(self, block, loop=None):
        self.out("{")
        self.indent += 1
        self.block(block, loop)
        self.indent -= 1
        self.out("}")
        self.last_line = None   # control flow may arrive here from elsewhere

    # -- blocks and goto -----------------------------------------------------------------------

    def block(self, block, loop=None):
        """Emits a block. `loop` is the LuaLoop whose body this block is, if any."""
        wrappers = self.plan_gotos(block, loop)
        self.emit_range(block, 0, len(block.body) - 1, wrappers)

    def plan_gotos(self, block, loop):
        """Decides how each goto aimed at a label of this block is emitted. Returns the wrapper
        ranges (Wrapper objects) this block needs."""
        refs = getattr(block, "goto_refs", None)
        if not refs:
            return []
        by_label = {}
        for g, k, j in refs:
            by_label.setdefault(j, []).append((g, k))
        wrappers = []
        n = len(block.body)
        for j, gs in sorted(by_label.items()):
            at_end = all(type(x) is A.Label for x in block.body[j:])
            forward = [(g, k) for g, k in gs if k < j]
            backward = [(g, k) for g, k in gs if k > j]
            if forward:
                if at_end and loop is not None:
                    for g, _ in forward:
                        g.plan = GotoPlan("loop-continue", loop=loop)
                else:
                    w = Wrapper(min(k for _, k in forward), j - 1, "forward")
                    wrappers.append(w)
                    for g, _ in forward:
                        g.plan = GotoPlan("forward", wrapper=w)
            if backward:
                w = Wrapper(j + 1, max(k for _, k in backward), "backward")
                wrappers.append(w)
                for g, _ in backward:
                    g.plan = GotoPlan("backward", wrapper=w)
        # Wrapped ranges must nest or be apart; crossing jumps have no structured form.
        for a in wrappers:
            for b in wrappers:
                if a is not b and a.start < b.start <= a.end < b.end:
                    raise EmitError(f"line {block.body[b.start].line}: crossing goto jumps are not supported")
        return wrappers

    def emit_range(self, block, lo, hi, wrappers):
        i = lo
        while i <= hi:
            # The outermost wrapper starting here (largest range first).
            starting = [w for w in wrappers if w.start == i and w.end <= hi]
            if starting:
                w = max(starting, key=lambda w: w.end)
                inner = [x for x in wrappers if x is not w and w.start <= x.start and x.end <= w.end]
                w.frame = self.push_frame()
                self.out("while ( true )")
                self.out("{")
                self.indent += 1
                self.emit_range(block, w.start, w.end, inner)
                self.out("break;")
                self.indent -= 1
                self.out("}")
                self.last_line = None
                self.pop_frame()
                i = w.end + 1
                continue
            self.stat(block.body[i])
            i += 1

    def resolve_gotos(self, block):
        """Pre-pass over this function's blocks (not nested functions): links each goto to the
        block and index of its label, recording (goto, index of the statement in that block
        that contains the goto, label index) on the label's block."""
        self._scan_block(block, [])

    def _scan_block(self, block, chain):
        labels = {}
        for i, st in enumerate(block.body):
            if type(st) is A.Label:
                if st.name in labels:
                    raise EmitError(f"line {st.line}: label '{st.name}' already defined")
                labels[st.name] = i
        block.labels = labels
        entry = [block, 0]
        chain = chain + [entry]
        for i, st in enumerate(block.body):
            entry[1] = i
            t = type(st)
            if t is A.Goto:
                for b, idx in reversed(chain):
                    j = b.labels.get(st.label)
                    if j is not None:
                        if not hasattr(b, "goto_refs") or b.goto_refs is None:
                            b.goto_refs = []
                        b.goto_refs.append((st, idx, j))
                        break
                else:
                    raise EmitError(f"line {st.line}: no visible label '{st.label}' for goto")
            for sub in self._sub_blocks(st):
                self._scan_block(sub, chain)

    @staticmethod
    def _sub_blocks(st):
        t = type(st)
        if t in (A.Do, A.While, A.Repeat, A.NumFor, A.GenFor):
            return [st.block]
        if t is A.If:
            return st.blocks + ([st.orelse] if st.orelse is not None else [])
        return []

    def has_continue(self, body):
        """True if `continue` (or a goto to the end of the body) targets this loop body."""
        for st in body.body:
            t = type(st)
            if t is A.Continue:
                return True
            if t in (A.While, A.Repeat, A.NumFor, A.GenFor):
                continue
            for sub in self._sub_blocks(st):
                if self.has_continue(sub):
                    return True
        for g, k, j in getattr(body, "goto_refs", None) or []:
            if k < j and all(type(x) is A.Label for x in body.body[j:]):
                return True
        return False

    # -- assignments ---------------------------------------------------------------------------

    def store(self, target, value):
        """Assigns a C# value to a Name or Index target (typed for number locals)."""
        if type(target) is A.Name:
            if target.var is None:
                name = cs_string(target.name)
                self.out(f"env.SetGlobalSlot( {self.global_slot(target.name)} ??= env.G.SlotFor( {name} ), {name}, {value} );")
            else:
                self.assign_var(target.var, value)
        elif is_num(target.key):
            self.out(f"LuaOps.SetIndexNum( {self.expr(target.obj)}, {self.num_expr(target.key)}, {value} );")
        elif type(target.key) is A.String:
            # (Inlining this lookup was measured: ~15% faster field access for 1.5x more generated
            # code, i.e. longer load times. Not worth it; the helper stays.)
            self.out(f"LuaOps.SetIndexStr( {self.expr(target.obj)}, {cs_string(target.key.value)}, {value} );")
        else:
            self.out(f"LuaOps.SetIndex( {self.expr(target.obj)}, {self.expr(target.key)}, {value} );")

    @staticmethod
    def target_var(target):
        return target.var if type(target) is A.Name else None

    def values(self, exprs, count, vars_=None):
        """C# expressions for exactly `count` values from an expression list (Lua adjustment).
        vars_[i], when given, is the variable receiving value i: number locals get typed code.
        May emit statements (a temp array for a trailing multi-value expression)."""
        vars_ = vars_ or [None] * count
        if not exprs:
            return ["0" if v is not None and v.num and not v.captured else "null" for v in vars_]
        result = []
        multi_tail = A.is_multi(exprs[-1]) and len(exprs) <= count
        fixed = exprs[:-1] if multi_tail else exprs
        for i, x in enumerate(fixed):
            if i < count:
                result.append(self.value_for(vars_[i], x))
            else:
                # Extra expressions are still evaluated (they may have side effects).
                self.out(f"LuaOps.Discard( {self.expr(x) if not A.is_multi(x) else self.multi(x)} );")
        if multi_tail:
            need = count - len(fixed)
            if need == 1:
                # A call returns its first value (null for none), and `...` reads its own: no array needed.
                result.append(self.expr(exprs[-1]))
            else:
                arr = f"r{len(self.lines)}"
                self.out(f"var {arr} = {self.multi(exprs[-1])};")
                result.extend(f"LuaOps.At( {arr}, {k} )" for k in range(need))
        while len(result) < count:
            result.append("null")
        return result

    def local(self, s):
        vals = self.values(s.exprs, len(s.vars), s.vars)
        if len(s.vars) == 1:
            self.declare_var(s.vars[0], vals[0])
            return
        # Evaluate everything before any new name exists.
        tmps = []
        for var, v in zip(s.vars, vals):
            n = f"r{len(self.lines)}_{len(tmps)}"
            self.out(f"{'double' if var.num and not var.captured else 'object'} {n} = {v};")
            tmps.append(n)
        for var, n in zip(s.vars, tmps):
            self.declare_var(var, n)

    def assign(self, s):
        tvars = [self.target_var(t) for t in s.targets]
        if len(s.targets) == 1 and len(s.exprs) == 1:
            self.store(s.targets[0], self.value_for(tvars[0], s.exprs[0]))
            return
        # Lua evaluates all right-hand sides before assigning.
        vals = self.values(s.exprs, len(s.targets), tvars)
        tmps = []
        for var, v in zip(tvars, vals):
            n = f"r{len(self.lines)}_{len(tmps)}"
            self.out(f"{'double' if var is not None and var.num and not var.captured else 'object'} {n} = {v};")
            tmps.append(n)
        for target, n in zip(s.targets, tmps):
            self.store(target, n)

    def ret(self, s):
        if self.parts is not None:
            self.out("done = true;")
        # Calling convention: return the first result; set LuaOps.S.Multi to Empty (none),
        # null (exactly one) or the whole array (several). Values are computed before Multi is
        # set, since computing them may call functions that set it.
        if not s.exprs:
            self.out("LuaOps.S.Multi = LuaOps.Empty;")
            self.out("return null;")
        elif len(s.exprs) == 1 and type(s.exprs[0]) in (A.Call, A.MethodCall):
            self.out(f"return {self.call(s.exprs[0])};")      # the callee already set Multi
        elif len(s.exprs) == 1 and type(s.exprs[0]) is A.Vararg:
            self.check_vararg(s.exprs[0])
            self.out("return LuaOps.Ret( va );")
        elif len(s.exprs) == 1:
            self.uses_rv = True
            self.out(f"rv = {self.expr(s.exprs[0])};")
            self.out("LuaOps.S.Multi = null;")
            self.out("return rv;")
        else:
            self.out(f"return LuaOps.Ret( {self.args(s.exprs)} );")

    # -- loops ---------------------------------------------------------------------------------

    def repeat(self, s):
        outer = self.push_frame()
        self.out("while ( true )")
        self.out("{")
        self.indent += 1
        if not self.has_continue(s.block):
            # repeat body until c  ->  while (true) { body; if (c) break; }
            self.lua_loops.append(LuaLoop(outer, outer, "continue"))
            self.block(s.block, self.lua_loops[-1])
            self.lua_loops.pop()
        else:
            # `continue` must still reach the condition, which can see the body's top-level
            # locals: declare those first, run the body in a one-shot loop that continue
            # breaks out of, then test.
            for st in s.block.body:
                for v in (st.vars if type(st) is A.Local else [st.var] if type(st) is A.LocalFunction else []):
                    self.declare_var(v)
                    self.predeclared.add(v)
            once = self.push_frame()
            self.out("while ( true )")
            self.out("{")
            self.indent += 1
            self.lua_loops.append(LuaLoop(outer, once, "break"))
            self.block(s.block, self.lua_loops[-1])
            self.lua_loops.pop()
            self.out("break;")
            self.indent -= 1
            self.out("}")
            self.pop_frame()
        self.last_line = None
        self.set_line(s.cond.line)
        self.out(f"if ( {self.cond(s.cond)} ) break;")
        self.indent -= 1
        self.out("}")
        self.last_line = None
        self.pop_frame()

    def numfor(self, s):
        n = len(self.lines)
        start, stop = f"fs{n}", f"fe{n}"
        self.out(f"double {start} = {self.for_bound(s.start, 'initial')};")
        self.out(f"double {stop} = {self.for_bound(s.stop, 'limit')};")
        if s.step is None or (type(s.step) is A.Number):
            step_value = 1.0 if s.step is None else s.step.value
            if step_value == 0:
                # Lua loops forever on a zero step; keep that (rare, and the loop guard stops it).
                test = "true"
            else:
                test = f"i{n} <= {stop}" if step_value > 0 else f"i{n} >= {stop}"
            step = cs_double(step_value)
        else:
            step = f"fst{n}"
            self.out(f"double {step} = {self.for_bound(s.step, 'step')};")
            test = f"( {step} > 0 ? i{n} <= {stop} : i{n} >= {stop} )"
        frame = self.push_frame()
        self.out(f"for ( double i{n} = {start}; {test}; i{n} += {step} )")
        self.out("{")
        self.indent += 1
        # The loop variable is a fresh local each iteration (closures see that iteration's value).
        self.declare_var(s.var, f"i{n}" if s.var.num and not s.var.captured else f"LuaOps.Num( i{n} )")
        self.last_line = None
        self.lua_loops.append(LuaLoop(frame, frame, "continue"))
        self.block(s.block, self.lua_loops[-1])
        self.lua_loops.pop()
        self.indent -= 1
        self.out("}")
        self.last_line = None
        self.pop_frame()

    def for_bound(self, e, what):
        if is_num(e):
            return self.num_expr(e)
        return f"LuaOps.ForNumber( {self.expr(e)}, \"{what}\" )"

    def genfor(self, s):
        n = len(self.lines)
        it = f"it{n}"
        # Iterator triple: function, state, control. LuaOps.ForIn adjusts the list to 3 values.
        self.out(f"var {it} = LuaOps.ForIn( {self.args(s.exprs)} );")
        frame = self.push_frame()
        self.out("while ( true )")
        self.out("{")
        self.indent += 1
        r = f"fr{n}"
        self.out(f"var {r} = {it}.Next();")
        self.out(f"if ( {r} is null ) break;")
        for k, v in enumerate(s.vars):
            self.declare_var(v, f"LuaOps.At( {r}, {k} )")
        self.last_line = None
        self.lua_loops.append(LuaLoop(frame, frame, "continue"))
        self.block(s.block, self.lua_loops[-1])
        self.lua_loops.pop()
        self.indent -= 1
        self.out("}")
        self.last_line = None
        self.pop_frame()

    # -- whole function ------------------------------------------------------------------------

    def body_parts(self):
        """Splits a big main chunk into several methods, each run by RunPart. Breen compiles a method when it
        is first called, in one go, so a sound list of 180 entries used to stop the game for most of a second;
        the loader runs the parts in separate frames. False if the chunk is small or can't be split."""
        block = self.file.main_block
        weights = [own_weight(s) for s in block.body]
        if sum(weights) <= PART_WEIGHT * 1.25 or any(type(n) in (A.Goto, A.Label) for s in block.body for n in own_nodes(s)):
            return False
        for s in block.body:
            if type(s) is A.Local:
                self.part_locals.extend(s.vars)
            elif type(s) is A.LocalFunction:
                self.part_locals.append(s.var)
        self.predeclared.update(self.part_locals)
        self.parts = []
        lo = weight = 0
        for i, w in enumerate(weights):
            weight += w
            last = i == len(weights) - 1
            if not last and weight + weights[i + 1] <= PART_WEIGHT:
                continue
            self.lines, self.last_line = [], None
            self.temps = self.max_temps = 0
            self.uses_ex = self.uses_rv = False
            self.emit_range(block, lo, i, [])
            self.parts.append((self.lines, self.max_temps, self.uses_ex, self.uses_rv))
            lo, weight = i + 1, 0
        return True

    def body(self):
        node = self.node
        block = node.block if node is not None else self.file.main_block
        if node is not None:
            for k, v in enumerate(node.param_vars):
                self.declare_var(v, f"a{k}" if self.fixed_arity else f"LuaOps.At( args, {k} )")
        if self.info.has_vararg:
            nparams = len(node.params) if node is not None else 0
            self.out(f"var va = LuaOps.Rest( args, {nparams} );")
        self.resolve_gotos(block)
        self.block(block)
        if not block.body or type(block.body[-1]) is not A.Return:
            self.out("LuaOps.S.Multi = LuaOps.Empty;")
            self.out("return null;")


def own_nodes(node):
    """The node and everything below it that is emitted into the same method (not nested functions' bodies)."""
    stack = [node]
    while stack:
        n = stack.pop()
        yield n
        if type(n) is A.Function:
            continue
        for f in n.fields:
            v = getattr(n, f)
            if isinstance(v, A.Node):
                stack.append(v)
            elif isinstance(v, list):
                stack.extend(x for x in v if isinstance(x, A.Node))


def own_weight(node):
    return sum(1 for _ in own_nodes(node))


class FileEmitter:
    def __init__(self, chunk_name):
        self.chunk = chunk_name
        self.key = file_key(chunk_name)
        self.classes = []          # emitted class texts, inner functions first
        self.numbers = {}          # double -> const field name
        self.main_block = None
        self.split = False         # the main chunk is several methods (FunctionEmitter.body_parts)

    def number_const(self, value):
        # -0.0 and 0.0 are different constants.
        k = (value, math.copysign(1, value))
        name = self.numbers.get(k)
        if name is None:
            name = f"N{len(self.numbers)}"
            self.numbers[k] = name
        # The class name is filled in at the end (it depends on every constant, see emit).
        return f"K_@@.{name}"

    def emit_function(self, info, node):
        cls = f"F_{self.key}_{info.index}"
        fe = FunctionEmitter(self, info, node)
        if node is None and fe.body_parts():
            return self.emit_parts(cls, fe)
        fe.body()
        name = (node.name if node is not None and node.name else
                "main chunk" if node is None else "anonymous")
        line = node.line if node is not None else 0
        fields = "".join(f"\treadonly LuaCell {fe.var_name(v)};\n" for v in info.upvalues)
        # Cached _G slots, filled on first use (one host lookup per closure, then a field read).
        fields += "".join(f"\tLuaSlot {f};\n" for f in fe.global_slots.values())
        ctor_params = "".join(f", LuaCell {fe.var_name(v)}" for v in info.upvalues)
        ctor_body = "".join(f" this.{fe.var_name(v)} = {fe.var_name(v)};" for v in info.upvalues)
        temps = ""
        if fe.max_temps:
            temps = "\t\t\tobject " + ", ".join(f"t{i} = null" for i in range(fe.max_temps)) + ";\n"
        if fe.uses_ex:
            temps += "\t\t\tint ex = 0;\n"
        if fe.uses_rv:
            temps += "\t\t\tobject rv = null;\n"

        k = fe.nparams
        if fe.fixed_arity:
            params = ", ".join(f"object a{i}" for i in range(k))
            signature = f"public override object Invoke{k}( {params} )".replace("(  )", "()")
            # The other entry points forward to this one (missing arguments are nil, extra ignored).
            forwards = ""
            for j in range(4):
                if j == k:
                    continue
                jp = ", ".join(f"object a{i}" for i in range(j))
                fwd = ", ".join([f"a{i}" if i < j else "null" for i in range(k)])
                forwards += f"\tpublic override object Invoke{j}( {jp} ) => Invoke{k}( {fwd} );\n".replace("(  )", "()")
            fwd_n = ", ".join(f"LuaOps.At( args, {i} )" for i in range(k))
            forwards += f"\tpublic override object InvokeN( object[] args ) => Invoke{k}( {fwd_n} );\n".replace("(  )", "()")
        else:
            signature = "public override object InvokeN( object[] args )"
            forwards = ""

        text = (
            f"public sealed class {cls} : LuaFunction\n"
            f"{{\n"
            f"\t{'' if fe.sets_env else 'readonly '}LuaEnv env;\n"
            f"{fields}"
            f"\tpublic {cls}( LuaEnv env{ctor_params} ) {{ this.env = env;{ctor_body} }}\n"
            f"\tpublic override string Name => {cs_string(name)};\n"
            f"\tpublic override string Source => {cs_string(self.chunk)};\n"
            f"\tpublic override int Line => {line};\n"
            f"{SMALL_HELPERS if fe.uses_small else ''}"
            f"{forwards}"
            f"\t{signature}\n"
            f"\t{{\n"
            f"\t\tint ln = {line};\n"
            f"\t\ttry\n"
            f"\t\t{{\n"
            # A literal, not LuaOps.MaxDepth: Breen won't compile a method that reads another
            # script type's const (PHASE0_RESULTS.md, "Speed work").
            f"\t\t\tif ( ++LuaOps.S.Depth > {MAX_DEPTH} ) throw LuaOps.Overflow();\n"
            f"{temps}"
            + "\n".join(fe.lines) + "\n"
            f"\t\t}}\n"
            f"\t\tcatch ( Exception e )\n"
            f"\t\t{{\n"
            f"\t\t\tthrow LuaOps.Rethrow( e, this, ln );\n"
            f"\t\t}}\n"
            f"\t\tfinally\n"
            f"\t\t{{\n"
            f"\t\t\tLuaOps.S.Depth--;\n"
            f"\t\t}}\n"
            f"\t}}\n"
            f"}}\n"
        )
        self.classes.append(text)
        return cls

    def emit_parts(self, cls, fe):
        """The class of a main chunk split by body_parts. Invoking it runs every part."""
        fields = "".join(f"\t{'LuaCell' if v.captured else 'double' if v.num else 'object'} {fe.var_name(v)};\n"
                         for v in fe.part_locals)
        fields += "".join(f"\tLuaSlot {f};\n" for f in fe.global_slots.values())
        methods, cases = [], []
        for i, (lines, max_temps, uses_ex, uses_rv) in enumerate(fe.parts):
            temps = ""
            if max_temps:
                temps = "\t\t\tobject " + ", ".join(f"t{k} = null" for k in range(max_temps)) + ";\n"
            if uses_ex:
                temps += "\t\t\tint ex = 0;\n"
            if uses_rv:
                temps += "\t\t\tobject rv = null;\n"
            cases.append(f"\t\t\tcase {i}: return P{i}( va );\n")
            methods.append(
                f"\tobject P{i}( object[] va )\n\t{{\n\t\tint ln = 0;\n\t\ttry\n\t\t{{\n"
                f"\t\t\tif ( ++LuaOps.S.Depth > {MAX_DEPTH} ) throw LuaOps.Overflow();\n{temps}" + "\n".join(lines) +
                f"\n\t\t\treturn null;\n\t\t}}\n\t\tcatch ( Exception e )\n\t\t{{\n\t\t\tthrow LuaOps.Rethrow( e, this, ln );\n\t\t}}\n"
                f"\t\tfinally\n\t\t{{\n\t\t\tLuaOps.S.Depth--;\n\t\t}}\n\t}}\n")
        self.classes.append(
            f"public sealed class {cls} : LuaFunction\n{{\n"
            f"\t{'' if fe.sets_env else 'readonly '}LuaEnv env;\n{fields}\tbool done;\n"
            f"\tpublic {cls}( LuaEnv env ) {{ this.env = env; }}\n"
            f"\tpublic override string Name => \"main chunk\";\n"
            f"\tpublic override string Source => {cs_string(self.chunk)};\n"
            f"\tpublic override int Line => 0;\n"
            f"{SMALL_HELPERS if fe.uses_small else ''}"
            f"\tpublic bool Done() => done;\n"
            f"\tpublic object RunPart( int part, object[] va )\n\t{{\n\t\tswitch ( part )\n\t\t{{\n{''.join(cases)}\t\t}}\n\t\treturn null;\n\t}}\n"
            f"\tpublic override object InvokeN( object[] args )\n\t{{\n\t\tdone = false;\n"
            f"\t\tfor ( int i = 0; i < {len(fe.parts)}; i++ )\n\t\t{{\n\t\t\tvar r = RunPart( i, args );\n\t\t\tif ( done ) return r;\n\t\t}}\n"
            f"\t\tLuaOps.S.Multi = LuaOps.Empty;\n\t\treturn null;\n\t}}\n"
            + "".join(methods) + "}\n")
        # The loader finds this one as "<chunk>#parts": every Invoke0 runs the next part and returns true while
        # there are more. (An extra chunk rather than members of LuaFunction: older loaders just ignore it.)
        self.classes.append(
            f"public sealed class S_{self.key} : LuaFunction\n{{\n"
            f"\treadonly {cls} main;\n\tint next;\n"
            f"\tpublic S_{self.key}( LuaEnv env ) {{ main = new {cls}( env ); }}\n"
            f"\tpublic override string Name => \"main chunk\";\n"
            f"\tpublic override string Source => {cs_string(self.chunk)};\n"
            f"\tpublic override object Invoke0()\n\t{{\n\t\tmain.RunPart( next++, LuaOps.Empty );\n"
            f"\t\treturn main.Done() || next >= {len(fe.parts)} ? LuaOps.False : LuaOps.True;\n\t}}\n}}\n"
            f"\npublic sealed class CS_{self.key} : LuaChunk\n{{\n"
            f"\tpublic override string Source => {cs_string(self.chunk + '#parts')};\n"
            f"\tpublic override LuaFunction Load( LuaEnv env ) => new S_{self.key}( env );\n}}\n")
        self.split = True
        return cls

    def emit(self, block):
        functions = resolve(block)
        infer(block)
        self.main_block = block
        main_cls = self.emit_function(functions[0], None)
        consts = "".join(f"\tpublic static readonly object {name} = {cs_double(k[0])};\n"
                         for k, name in self.numbers.items())
        # Breen keeps static field values when a type is reloaded, so a class whose constants
        # change must get a new name: hash the constants into it.
        const_key = self.key + "_" + hashlib.sha1(consts.encode("utf-8")).hexdigest()[:8]
        self.classes = [c.replace("K_@@.", f"K_{const_key}.") for c in self.classes]
        header = (f"// Generated by gmodcompat_translator from {self.chunk}. Do not edit.\n"
                  f"// Each Lua function is a class: script lambdas die when other script files load.\n\n")
        const_cls = f"public static class K_{const_key}\n{{\n{consts}}}\n\n" if consts else ""
        chunk_cls = (f"public sealed class C_{self.key} : LuaChunk\n{{\n"
                     f"\tpublic override string Source => {cs_string(self.chunk)};\n"
                     f"\tpublic override LuaFunction Load( LuaEnv env ) => new {main_cls}( env );\n}}\n\n")
        register = f"LuaRegistry.Add( new C_{self.key}() );\n"
        if self.split:
            register += f"LuaRegistry.Add( new CS_{self.key}() );\n"
        return header + const_cls + "\n".join(self.classes) + "\n" + chunk_cls + register
