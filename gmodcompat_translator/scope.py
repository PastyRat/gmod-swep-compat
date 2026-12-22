"""
Scope analysis: resolves every name to a local Variable or a global, and works out closures.

Generated C# has no lambdas (they die whenever another script file loads; see PHASE0_RESULTS.md),
so each Lua function becomes a class. A local that an inner function uses is "captured": it lives
in a shared LuaCell, and every function between its owner and the user carries that cell as a
field ("upvalue"). Locals nobody captures stay plain C# locals.
"""

from . import ast as A


class Variable:
    __slots__ = ("name", "id", "owner", "captured", "assigned_after_init", "kind", "num")

    def __init__(self, name, vid, owner, kind):
        self.name = name
        self.id = vid               # unique within the file
        self.owner = owner          # FunctionInfo that declares it
        self.captured = False       # used by an inner function -> stored in a LuaCell
        self.assigned_after_init = False
        self.kind = kind            # "local", "param", "for", "localfunc"
        self.num = False            # only ever holds numbers: a C# double (numtypes.infer)

    def __repr__(self):
        return f"Variable({self.name}#{self.id}{' captured' if self.captured else ''})"


class FunctionInfo:
    __slots__ = ("node", "parent", "index", "upvalues", "upvalue_set", "has_vararg", "uses_vararg")

    def __init__(self, node, parent, index):
        self.node = node
        self.parent = parent
        self.index = index          # file-wide function number; 0 is the main chunk
        self.upvalues = []          # captured Variables this function needs, in first-use order
        self.upvalue_set = set()
        self.has_vararg = node.is_vararg if node is not None else True
        self.uses_vararg = False


class Scope:
    __slots__ = ("vars", "parent", "func")

    def __init__(self, parent, func):
        self.vars = {}
        self.parent = parent
        self.func = func


class Resolver:
    def __init__(self):
        self.next_var = 0
        self.functions = []         # every FunctionInfo, index order
        self.scope = None
        self.func = None

    # -- scopes --------------------------------------------------------------------------------

    def push(self, func=None):
        self.scope = Scope(self.scope, func or self.func)

    def pop(self):
        self.scope = self.scope.parent

    def declare(self, name, kind):
        v = Variable(name, self.next_var, self.func, kind)
        self.next_var += 1
        self.scope.vars[name] = v
        return v

    def lookup(self, name):
        s = self.scope
        while s is not None:
            v = s.vars.get(name)
            if v is not None:
                return v
            s = s.parent
        return None

    def use(self, name_node, assign=False):
        v = self.lookup(name_node.name)
        name_node.var = v
        if v is None:
            return
        if assign:
            v.assigned_after_init = True
        if v.owner is not self.func:
            v.captured = True
            # Every function from here up to (not including) the owner carries the cell.
            f = self.func
            while f is not v.owner:
                if v not in f.upvalue_set:
                    f.upvalue_set.add(v)
                    f.upvalues.append(v)
                f = f.parent

    # -- functions -----------------------------------------------------------------------------

    def function(self, node, is_main=False):
        info = FunctionInfo(None if is_main else node, self.func, len(self.functions))
        if is_main:
            info.has_vararg = True
        self.functions.append(info)
        outer_func, outer_scope = self.func, self.scope
        self.func = info
        self.push(info)
        if not is_main:
            node.info = info
            node.param_vars = [self.declare(p, "param") for p in node.params]
            self.block_body(node.block)
        self.pop()
        self.func, self.scope = outer_func, outer_scope
        return info

    def main(self, block):
        info = FunctionInfo(None, None, 0)
        info.has_vararg = True
        self.functions.append(info)
        self.func = info
        self.push(info)
        self.block_body(block)
        self.pop()
        self.func = None
        return info

    # -- statements ----------------------------------------------------------------------------

    def block(self, block):
        self.push()
        block.scope = self.scope
        self.block_body(block)
        self.pop()

    def block_body(self, block):
        block.scope = self.scope
        for stat in block.body:
            self.stat(stat)

    def stat(self, s):
        t = type(s)
        if t is A.Local:
            for e in s.exprs:
                self.expr(e)
            # Declared after the initialisers: `local x = x` reads the outer x.
            s.vars = [self.declare(n, "local") for n in s.names]
        elif t is A.Assign:
            for e in s.exprs:
                self.expr(e)
            for target in s.targets:
                if type(target) is A.Name:
                    self.use(target, assign=True)
                else:
                    self.expr(target)
        elif t is A.CallStat:
            self.expr(s.call)
        elif t is A.Do:
            self.block(s.block)
        elif t is A.While:
            self.expr(s.cond)
            self.block(s.block)
        elif t is A.Repeat:
            # The condition sees the body's locals.
            self.push()
            s.block.scope = self.scope
            self.block_body(s.block)
            self.expr(s.cond)
            self.pop()
        elif t is A.If:
            for test, block in zip(s.tests, s.blocks):
                self.expr(test)
                self.block(block)
            if s.orelse is not None:
                self.block(s.orelse)
        elif t is A.NumFor:
            self.expr(s.start)
            self.expr(s.stop)
            if s.step is not None:
                self.expr(s.step)
            self.push()
            s.var = self.declare(s.name, "for")
            self.block_body(s.block)
            self.pop()
        elif t is A.GenFor:
            for e in s.exprs:
                self.expr(e)
            self.push()
            s.vars = [self.declare(n, "for") for n in s.names]
            self.block_body(s.block)
            self.pop()
        elif t is A.FunctionStat:
            if type(s.target) is A.Name:
                self.use(s.target, assign=True)
            else:
                self.expr(s.target)
            self.function(s.func)
        elif t is A.LocalFunction:
            # Declared before the body, so the function can call itself.
            s.var = self.declare(s.name, "localfunc")
            self.function(s.func)
        elif t is A.Return:
            for e in s.exprs:
                self.expr(e)
        elif t in (A.Break, A.Continue, A.Goto, A.Label):
            pass
        else:
            raise TypeError(f"unknown statement {t.__name__}")

    # -- expressions ---------------------------------------------------------------------------

    def expr(self, e):
        t = type(e)
        if t is A.Name:
            self.use(e)
        elif t is A.Index:
            self.expr(e.obj)
            self.expr(e.key)
        elif t is A.Call:
            self.expr(e.func)
            for a in e.args:
                self.expr(a)
        elif t is A.MethodCall:
            self.expr(e.obj)
            for a in e.args:
                self.expr(a)
        elif t is A.BinOp:
            self.expr(e.left)
            self.expr(e.right)
        elif t is A.UnOp:
            self.expr(e.operand)
        elif t is A.Paren:
            self.expr(e.expr)
        elif t is A.Function:
            self.function(e)
        elif t is A.Table:
            for item in e.items:
                if item.key is not None:
                    self.expr(item.key)
                self.expr(item.value)
        elif t is A.Vararg:
            self.func.uses_vararg = True
        elif t in (A.Nil, A.TrueExpr, A.FalseExpr, A.Number, A.String):
            pass
        else:
            raise TypeError(f"unknown expression {t.__name__}")


def resolve(block):
    """Annotates the tree in place. Returns the list of FunctionInfo (index 0 = main chunk)."""
    r = Resolver()
    r.main(block)
    return r.functions
