"""
Recursive-descent parser for GLua, producing the nodes in ast.py.

Operator precedence (Lua 5.1, low to high):
    or < and < comparison (< > <= >= ~= ==) < .. (right) < + - < * / % < unary (not # -) < ^ (right)
GMod's `&&`, `||`, `!`, `!=` arrive from the lexer already mapped to and/or/not/~=.
"""

from . import ast as A
from .lexer import LuaSyntaxError, tokenize

# (left binding power, right binding power), as in Lua's own parser.
BINARY = {
    "or": (1, 1), "and": (2, 2),
    "<": (3, 3), ">": (3, 3), "<=": (3, 3), ">=": (3, 3), "~=": (3, 3), "==": (3, 3),
    "..": (5, 4),                      # right associative
    "+": (6, 6), "-": (6, 6),
    "*": (7, 7), "/": (7, 7), "%": (7, 7),
    "^": (10, 9),                      # right associative, binds tighter than unary
}
UNARY_PRIORITY = 8

BLOCK_END = frozenset(("end", "else", "elseif", "until", "eof"))


class Parser:
    def __init__(self, source, chunk="?"):
        self.chunk = chunk
        self.toks = tokenize(source, chunk)
        self.i = 0
        self.tok = self.toks[0]
        # Each open function: tracks loops, for validating break/continue.
        self.loop_depth = [0]

    # -- token helpers -------------------------------------------------------------------------

    def error(self, message, tok=None):
        tok = tok or self.tok
        near = "<eof>" if tok.kind == "eof" else repr(tok.value) if tok.kind == "string" else str(tok.value)
        raise LuaSyntaxError(f"{message} near '{near}'", tok.line, self.chunk)

    def advance(self):
        t = self.tok
        self.i += 1
        self.tok = self.toks[self.i] if self.i < len(self.toks) else self.toks[-1]
        return t

    def check(self, value):
        t = self.tok
        return t.value == value and t.kind in ("op", "keyword")

    def accept(self, value):
        if self.check(value):
            return self.advance()
        return None

    def expect(self, value, what=None):
        if not self.check(value):
            self.error(f"'{value}' expected" + (f" (to close {what})" if what else ""))
        return self.advance()

    def expect_match(self, value, opener, open_line):
        if not self.check(value):
            if self.tok.line == open_line:
                self.error(f"'{value}' expected")
            self.error(f"'{value}' expected (to close '{opener}' at line {open_line})")
        return self.advance()

    def name(self):
        if self.tok.kind != "name":
            self.error("<name> expected")
        return self.advance().value

    def block_follows(self):
        t = self.tok
        return t.kind == "eof" or (t.kind == "keyword" and t.value in BLOCK_END)

    # -- blocks --------------------------------------------------------------------------------

    def chunk_block(self):
        block = self.block()
        if self.tok.kind != "eof":
            self.error("'<eof>' expected")
        return block

    def block(self):
        line = self.tok.line
        body = []
        while not self.block_follows():
            if self.check("return"):
                body.append(self.return_stat())
                break
            stat = self.statement()
            if stat is not None:
                body.append(stat)
        return A.Block(line, body)

    def return_stat(self):
        line = self.advance().line
        exprs = []
        if not self.block_follows() and not self.check(";"):
            exprs = self.expr_list()
        self.accept(";")
        if not self.block_follows():
            self.error("'end' expected")
        return A.Return(line, exprs)

    # -- statements ----------------------------------------------------------------------------

    def statement(self):
        t = self.tok
        line = t.line
        if t.kind == "op":
            if t.value == ";":
                self.advance()
                return None
            if t.value == "::":
                self.advance()
                name = self.name()
                self.expect("::")
                return A.Label(line, name)
        elif t.kind == "keyword":
            v = t.value
            if v == "if":
                return self.if_stat()
            if v == "while":
                self.advance()
                cond = self.expr()
                self.expect("do")
                block = self.loop_block()
                self.expect_match("end", "while", line)
                return A.While(line, cond, block)
            if v == "do":
                self.advance()
                block = self.block()
                self.expect_match("end", "do", line)
                return A.Do(line, block)
            if v == "for":
                return self.for_stat()
            if v == "repeat":
                self.advance()
                block = self.loop_block()
                self.expect_match("until", "repeat", line)
                cond = self.expr()
                return A.Repeat(line, block, cond)
            if v == "function":
                return self.function_stat()
            if v == "local":
                self.advance()
                if self.accept("function"):
                    name = self.name()
                    func = self.function_body(line, name)
                    return A.LocalFunction(line, name, func)
                names = [self.name()]
                while self.accept(","):
                    names.append(self.name())
                exprs = self.expr_list() if self.accept("=") else []
                return A.Local(line, names, exprs)
            if v == "return":
                self.error("'return' must be the last statement in a block")
            if v == "break":
                self.advance()
                if self.loop_depth[-1] == 0:
                    self.error("no loop to break", t)
                return A.Break(line)
            if v == "continue":
                self.advance()
                if self.loop_depth[-1] == 0:
                    self.error("no loop to continue", t)
                return A.Continue(line)
            if v == "goto":
                self.advance()
                return A.Goto(line, self.name())
        return self.expr_stat()

    def loop_block(self):
        self.loop_depth[-1] += 1
        try:
            return self.block()
        finally:
            self.loop_depth[-1] -= 1

    def if_stat(self):
        line = self.advance().line
        tests, blocks = [self.expr()], []
        self.expect("then")
        blocks.append(self.block())
        orelse = None
        while True:
            if self.accept("elseif"):
                tests.append(self.expr())
                self.expect("then")
                blocks.append(self.block())
            elif self.accept("else"):
                orelse = self.block()
                self.expect_match("end", "if", line)
                break
            else:
                self.expect_match("end", "if", line)
                break
        return A.If(line, tests, blocks, orelse)

    def for_stat(self):
        line = self.advance().line
        first = self.name()
        if self.accept("="):
            start = self.expr()
            self.expect(",")
            stop = self.expr()
            step = self.expr() if self.accept(",") else None
            self.expect("do")
            block = self.loop_block()
            self.expect_match("end", "for", line)
            return A.NumFor(line, first, start, stop, step, block)
        names = [first]
        while self.accept(","):
            names.append(self.name())
        self.expect("in")
        exprs = self.expr_list()
        self.expect("do")
        block = self.loop_block()
        self.expect_match("end", "for", line)
        return A.GenFor(line, names, exprs, block)

    def function_stat(self):
        line = self.advance().line
        tok = self.tok
        target = A.Name(tok.line, self.name())
        full = target.name
        is_method = False
        while True:
            if self.accept("."):
                key = self.name()
                full += "." + key
                target = A.Index(line, target, A.String(line, key))
            elif self.accept(":"):
                key = self.name()
                full += ":" + key
                target = A.Index(line, target, A.String(line, key))
                is_method = True
                break
            else:
                break
        func = self.function_body(line, full, is_method)
        return A.FunctionStat(line, target, is_method, func)

    def expr_stat(self):
        line = self.tok.line
        target = self.suffixed_expr()
        if self.check("=") or self.check(","):
            targets = [target]
            while self.accept(","):
                targets.append(self.suffixed_expr())
            self.expect("=")
            exprs = self.expr_list()
            for t in targets:
                if not isinstance(t, (A.Name, A.Index)):
                    self.error("syntax error (cannot assign to this)")
            return A.Assign(line, targets, exprs)
        if not isinstance(target, (A.Call, A.MethodCall)):
            self.error("syntax error (expression is not a statement)")
        if (isinstance(target, A.Call) and isinstance(target.func, A.Name) and target.func.name == "DEFINE_BASECLASS"
                and len(target.args) == 1):
            # GMod's own preprocessor macro: DEFINE_BASECLASS( x )  ->  local BaseClass = baseclass.Get( x )
            get = A.Index(line, A.Name(line, "baseclass"), A.String(line, "Get"))
            return A.Local(line, ["BaseClass"], [A.Call(line, get, target.args)])
        return A.CallStat(line, target)

    # -- functions -----------------------------------------------------------------------------

    def function_body(self, line, name=None, is_method=False):
        params = ["self"] if is_method else []
        is_vararg = False
        self.expect("(")
        if not self.check(")"):
            while True:
                if self.accept("..."):
                    is_vararg = True
                    break
                params.append(self.name())
                if not self.accept(","):
                    break
        self.expect(")")
        self.loop_depth.append(0)
        try:
            block = self.block()
        finally:
            self.loop_depth.pop()
        self.expect_match("end", "function", line)
        return A.Function(line, params, is_vararg, block, name)

    # -- expressions ---------------------------------------------------------------------------

    def expr_list(self):
        exprs = [self.expr()]
        while self.accept(","):
            exprs.append(self.expr())
        return exprs

    def expr(self, limit=0):
        t = self.tok
        if t.kind in ("keyword", "op") and t.value in ("not", "-", "#"):
            self.advance()
            operand = self.expr(UNARY_PRIORITY)
            left = self.fold_unary(t.line, t.value, operand)
        else:
            left = self.simple_expr()
        while True:
            t = self.tok
            if t.kind not in ("op", "keyword"):
                break
            prec = BINARY.get(t.value)
            if prec is None or prec[0] <= limit:
                break
            self.advance()
            right = self.expr(prec[1])
            left = A.BinOp(t.line, t.value, left, right)
        return left

    @staticmethod
    def fold_unary(line, op, operand):
        # Fold negative number literals, so "-1" is a constant.
        if op == "-" and isinstance(operand, A.Number):
            return A.Number(line, -operand.value)
        return A.UnOp(line, op, operand)

    def simple_expr(self):
        t = self.tok
        line = t.line
        if t.kind == "number":
            self.advance()
            return A.Number(line, t.value)
        if t.kind == "string":
            self.advance()
            return A.String(line, t.value)
        if t.kind == "keyword":
            if t.value == "nil":
                self.advance()
                return A.Nil(line)
            if t.value == "true":
                self.advance()
                return A.TrueExpr(line)
            if t.value == "false":
                self.advance()
                return A.FalseExpr(line)
            if t.value == "function":
                self.advance()
                return self.function_body(line)
        if t.kind == "op":
            if t.value == "...":
                self.advance()
                return A.Vararg(line)
            if t.value == "{":
                return self.table()
        return self.suffixed_expr()

    def primary_expr(self):
        t = self.tok
        if t.kind == "name":
            self.advance()
            return A.Name(t.line, t.value)
        if self.check("("):
            line = self.advance().line
            inner = self.expr()
            self.expect_match(")", "(", line)
            return A.Paren(line, inner)
        self.error("unexpected symbol")

    def suffixed_expr(self):
        e = self.primary_expr()
        while True:
            t = self.tok
            if t.kind == "op":
                if t.value == ".":
                    self.advance()
                    key_line = self.tok.line
                    e = A.Index(t.line, e, A.String(key_line, self.name()))
                    continue
                if t.value == "[":
                    self.advance()
                    key = self.expr()
                    self.expect("]")
                    e = A.Index(t.line, e, key)
                    continue
                if t.value == ":":
                    self.advance()
                    method = self.name()
                    e = A.MethodCall(t.line, e, method, self.call_args())
                    continue
                if t.value in ("(", "{"):
                    e = A.Call(t.line, e, self.call_args())
                    continue
            elif t.kind == "string":
                e = A.Call(t.line, e, self.call_args())
                continue
            return e

    def call_args(self):
        t = self.tok
        if t.kind == "string":
            self.advance()
            return [A.String(t.line, t.value)]
        if self.check("{"):
            return [self.table()]
        line = self.expect("(").line
        if self.check(")"):
            self.advance()
            return []
        args = self.expr_list()
        self.expect_match(")", "(", line)
        return args

    def table(self):
        line = self.expect("{").line
        # Items keep source order: it decides evaluation order, and only a call or `...` that is
        # the very last item expands to all its values.
        items = []
        while not self.check("}"):
            if self.check("["):
                self.advance()
                k = self.expr()
                self.expect("]")
                self.expect("=")
                items.append(A.TableItem(k.line, k, self.expr()))
            elif self.tok.kind == "name" and self.toks[self.i + 1].kind == "op" and self.toks[self.i + 1].value == "=":
                k_tok = self.advance()
                self.advance()
                items.append(A.TableItem(k_tok.line, A.String(k_tok.line, k_tok.value), self.expr()))
            else:
                value = self.expr()
                items.append(A.TableItem(value.line, None, value))
            if not (self.accept(",") or self.accept(";")):
                break
        self.expect_match("}", "{", line)
        return A.Table(line, items)


def parse(source, chunk="?"):
    """Parses a whole file. Raises LuaSyntaxError on bad input."""
    return Parser(source, chunk).chunk_block()
