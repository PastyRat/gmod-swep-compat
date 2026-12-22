"""
AST node classes. Every node has `line`, the source line it starts on.

Names that bind or reference variables (Name, Local, LocalFunction, the for-loop variables and
function parameters) get a `.var` attribute from scope analysis, pointing at a scope.Variable
(or None for globals).
"""


class Node:
    __slots__ = ("line",)
    fields = ()

    def __init__(self, line):
        self.line = line

    def __repr__(self):
        parts = ", ".join(f"{f}={getattr(self, f)!r}" for f in self.fields)
        return f"{type(self).__name__}({parts})"


def _node(name, fields, extra=()):
    """Defines a node class with the given fields (and extra, non-constructor slots)."""
    field_list = tuple(fields.split()) if fields else ()

    def __init__(self, line, *args):
        Node.__init__(self, line)
        if len(args) != len(field_list):
            raise TypeError(f"{name} takes {len(field_list)} fields, got {len(args)}")
        for f, v in zip(field_list, args):
            setattr(self, f, v)
        for e in extra:
            setattr(self, e, None)

    return type(name, (Node,), {"__slots__": field_list + tuple(extra), "fields": field_list,
                                "__init__": __init__})


# -- blocks and statements ---------------------------------------------------------------------

Block = _node("Block", "body", extra=("scope", "labels", "goto_refs"))  # body: [Stat]
Local = _node("Local", "names exprs", extra=("vars",))           # names: [str]
Assign = _node("Assign", "targets exprs")                       # targets: [Name|Index]
CallStat = _node("CallStat", "call")
Do = _node("Do", "block")
While = _node("While", "cond block")
Repeat = _node("Repeat", "block cond")
If = _node("If", "tests blocks orelse")                        # tests/blocks parallel; orelse Block|None
NumFor = _node("NumFor", "name start stop step block", extra=("var",))
GenFor = _node("GenFor", "names exprs block", extra=("vars",))
FunctionStat = _node("FunctionStat", "target is_method func")   # target: Name|Index chain
LocalFunction = _node("LocalFunction", "name func", extra=("var",))
Return = _node("Return", "exprs")
Break = _node("Break", "")
Continue = _node("Continue", "")
Goto = _node("Goto", "label", extra=("plan",))
Label = _node("Label", "name")

# -- expressions -------------------------------------------------------------------------------

Nil = _node("Nil", "")
TrueExpr = _node("TrueExpr", "")
FalseExpr = _node("FalseExpr", "")
Number = _node("Number", "value")                               # float
String = _node("String", "value")                               # byte string
Vararg = _node("Vararg", "")
Function = _node("Function", "params is_vararg block name",      # name: for tracebacks, may be None
                 extra=("param_vars", "info"))
Table = _node("Table", "items")                                  # items: [TableItem], in source order
TableItem = _node("TableItem", "key value")                      # key None = positional item
BinOp = _node("BinOp", "op left right")
UnOp = _node("UnOp", "op operand")                               # op: "not", "-", "#"
Name = _node("Name", "name", extra=("var",))
Index = _node("Index", "obj key")
Call = _node("Call", "func args")
MethodCall = _node("MethodCall", "obj method args")              # method: str
Paren = _node("Paren", "expr")                                   # truncates to one value

MULTI_VALUE = (Call, MethodCall, Vararg)


def is_multi(expr):
    """True for expressions that can produce several values (calls and `...`)."""
    return isinstance(expr, MULTI_VALUE)


def walk(node):
    """Yields node and every node below it, depth first."""
    stack = [node]
    while stack:
        n = stack.pop()
        if n is None:
            continue
        yield n
        for f in reversed(n.fields):
            v = getattr(n, f)
            if isinstance(v, Node):
                stack.append(v)
            elif isinstance(v, list):
                for item in reversed(v):
                    if isinstance(item, Node):
                        stack.append(item)
