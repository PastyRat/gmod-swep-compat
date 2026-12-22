"""
Number type inference: finds locals that only ever hold numbers, so the emitter can keep them
in C# `double` variables. Breen compiles typed double code to native speed (~1 ns per op);
the same work on boxed `object` values costs hundreds of ns (PHASE0_RESULTS.md, "Phase 2").

A local is a number local when:
  * no closure captures it (captured locals live in shared LuaCells holding objects), and
  * every value it is ever given is a number expression: a number literal, a number local, or
    + - * / % ^ and unary minus on number expressions (numeric-for loop variables count too).
Anything else (a parameter, a call result, `nil`, a missing initialiser, a table field...) could
be a non-number, and arithmetic with such a value could run a metamethod and return anything.

Optimistic fixed point: start by assuming every candidate is a number, then drop any whose
sources are not number expressions under the current assumption, until nothing changes. That
way `local i = 0  i = i + 1` stays a number.
"""

from . import ast as A

ARITH_OPS = frozenset(("+", "-", "*", "/", "%", "^"))


def is_num(e, nums=None):
    """True if expression e certainly evaluates to a number, given the number locals `nums`
    (None: use the flags infer() set on each variable)."""
    t = type(e)
    if t is A.Number:
        return True
    if t is A.Name:
        if e.var is None:
            return False
        return e.var in nums if nums is not None else e.var.num
    if t is A.Paren:
        return is_num(e.expr, nums)
    if t is A.UnOp:
        return e.op == "-" and is_num(e.operand, nums)
    if t is A.BinOp:
        return e.op in ARITH_OPS and is_num(e.left, nums) and is_num(e.right, nums)
    return False


def _sources(block, sources, unknown):
    """Records, for each local, the expressions assigned to it (or marks it unknown)."""
    for node in A.walk(block):
        t = type(node)
        if t is A.Local:
            n = len(node.exprs)
            multi_tail = n > 0 and A.is_multi(node.exprs[-1])
            for i, v in enumerate(node.vars):
                if i < n and not (multi_tail and i >= n - 1):
                    sources.setdefault(v, []).append(node.exprs[i])
                else:
                    unknown.add(v)        # nil, or a value from a call / `...`
        elif t is A.Assign:
            n = len(node.exprs)
            multi_tail = n > 0 and A.is_multi(node.exprs[-1])
            for i, target in enumerate(node.targets):
                if type(target) is not A.Name or target.var is None:
                    continue
                if i < n and not (multi_tail and i >= n - 1):
                    sources.setdefault(target.var, []).append(node.exprs[i])
                else:
                    unknown.add(target.var)
        elif t is A.NumFor:
            sources.setdefault(node.var, [])      # the loop itself only assigns numbers
        elif t is A.GenFor:
            unknown.update(node.vars)
        elif t is A.LocalFunction:
            unknown.add(node.var)
        elif t is A.FunctionStat:
            if type(node.target) is A.Name and node.target.var is not None:
                unknown.add(node.target.var)
        elif t is A.Function:
            if node.param_vars:
                unknown.update(node.param_vars)


def infer(block):
    """Marks number locals of a whole resolved file (call after scope.resolve). Returns the set."""
    sources, unknown = {}, set()
    _sources(block, sources, unknown)
    nums = {v for v in sources if v not in unknown and not v.captured}
    changed = True
    while changed:
        changed = False
        for v in list(nums):
            if not all(is_num(e, nums) for e in sources[v]):
                nums.discard(v)
                changed = True
    for v in nums:
        v.num = True
    return nums
