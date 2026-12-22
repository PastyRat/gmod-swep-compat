"""
Unit tests for the translator. Run:  python -m unittest discover -s tests -p "test_*.py"
"""

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from gmodcompat_translator import ast as A  # noqa: E402
from gmodcompat_translator.emit_csharp import EmitError, cs_double, cs_string  # noqa: E402
from gmodcompat_translator.lexer import LuaSyntaxError, tokenize  # noqa: E402
from gmodcompat_translator.numtypes import infer  # noqa: E402
from gmodcompat_translator.parser import parse  # noqa: E402
from gmodcompat_translator.scope import resolve  # noqa: E402
from gmodcompat_translator.translate import translate_source  # noqa: E402


def values(src):
    return [(t.kind, t.value) for t in tokenize(src)[:-1]]


class LexerTests(unittest.TestCase):
    def test_gmod_operators_map_to_lua(self):
        self.assertEqual(values("a != b && !c || d"),
                         [("name", "a"), ("op", "~="), ("name", "b"), ("keyword", "and"),
                          ("keyword", "not"), ("name", "c"), ("keyword", "or"), ("name", "d")])

    def test_gmod_comments(self):
        self.assertEqual(values("a // line\n/* block\n */ b"), [("name", "a"), ("name", "b")])
        toks = tokenize("a\n/* x\ny */\nb")
        self.assertEqual(toks[1].line, 4)

    def test_lua_comments(self):
        self.assertEqual(values("a --[==[ long ]] still ]==] b -- rest"), [("name", "a"), ("name", "b")])

    def test_numbers(self):
        nums = [v for k, v in values("1 1.5 .5 3. 0x10 0x1p4 1e3 1E-2 10LL 0xffULL") if k == "number"]
        self.assertEqual(nums, [1.0, 1.5, 0.5, 3.0, 16.0, 16.0, 1000.0, 0.01, 10.0, 255.0])

    def test_malformed_number(self):
        with self.assertRaises(LuaSyntaxError):
            tokenize("3e")

    def test_string_escapes_are_bytes(self):
        s = tokenize(r'"\65\x41\n\\\"\u{e9}"')[0].value
        self.assertEqual(s, 'AA\n\\"\xc3\xa9')       # é as its two UTF-8 bytes

    def test_z_escape_and_continuation(self):
        self.assertEqual(tokenize('"a\\z   \n  b"')[0].value, "ab")
        self.assertEqual(tokenize('"a\\\nb"')[0].value, "a\nb")

    def test_long_string_drops_first_newline(self):
        self.assertEqual(tokenize("[[\nhello]]")[0].value, "hello")
        self.assertEqual(tokenize("[==[a]]b]==]")[0].value, "a]]b")

    def test_cr_line_endings(self):
        toks = tokenize("a -- comment\rb\r\nc\n\rd")
        self.assertEqual([(t.value, t.line) for t in toks[:-1]], [("a", 1), ("b", 2), ("c", 3), ("d", 4)])

    def test_bom_is_skipped(self):
        self.assertEqual(values("\xef\xbb\xbfif x then end")[0], ("keyword", "if"))

    def test_continue_and_goto_are_keywords(self):
        self.assertEqual(values("continue goto"), [("keyword", "continue"), ("keyword", "goto")])

    def test_unfinished_string(self):
        with self.assertRaises(LuaSyntaxError):
            tokenize('"abc\nd"')


class ParserTests(unittest.TestCase):
    def expr(self, src):
        return parse("x = " + src).body[0].exprs[0]

    def test_precedence(self):
        e = self.expr("1 + 2 * 3 ^ 2 ^ 2")
        self.assertEqual((e.op, e.right.op, e.right.right.op, e.right.right.right.op), ("+", "*", "^", "^"))

    def test_concat_is_right_associative(self):
        e = self.expr("a .. b .. c")
        self.assertIsInstance(e.right, A.BinOp)
        self.assertEqual(e.right.op, "..")

    def test_unary_minus_and_power(self):
        e = self.expr("-2 ^ 2")
        self.assertIsInstance(e, A.UnOp)          # -(2^2), not (-2)^2
        self.assertEqual(self.expr("-2").value, -2.0)

    def test_comparison_below_concat(self):
        e = self.expr('a .. "x" == "yx"')
        self.assertEqual(e.op, "==")

    def test_method_function_gets_self(self):
        s = parse("function a.b:c(x) end").body[0]
        self.assertTrue(s.is_method)
        self.assertEqual(s.func.params, ["self", "x"])
        self.assertEqual(s.func.name, "a.b:c")

    def test_table_items_keep_order(self):
        t = self.expr('{ 1, x = 2, [3] = 4, f() }')
        self.assertEqual([i.key is None for i in t.items], [True, False, False, True])

    def test_call_syntax(self):
        body = parse('f "s" f { } f(1) o:m(2)').body
        self.assertEqual([type(s.call).__name__ for s in body], ["Call", "Call", "Call", "MethodCall"])

    def test_break_outside_loop(self):
        with self.assertRaises(LuaSyntaxError):
            parse("break")
        with self.assertRaises(LuaSyntaxError):
            parse("while true do local f = function() continue end end")

    def test_return_must_be_last(self):
        with self.assertRaises(LuaSyntaxError):
            parse("return 1 x = 2")
        parse("do return end x = 2")

    def test_not_a_statement(self):
        with self.assertRaises(LuaSyntaxError):
            parse("x")

    def test_goto_and_labels(self):
        body = parse("::a:: goto a").body
        self.assertIsInstance(body[0], A.Label)
        self.assertIsInstance(body[1], A.Goto)


class ScopeTests(unittest.TestCase):
    def test_captured_locals(self):
        tree = parse("local a, b = 1, 2 local function f() return a end")
        funcs = resolve(tree)
        a, b = tree.body[0].vars
        self.assertTrue(a.captured)
        self.assertFalse(b.captured)
        self.assertEqual(funcs[1].upvalues, [a])

    def test_upvalue_passes_through_middle_function(self):
        tree = parse("local x = 1 local function outer() return function() return x end end")
        funcs = resolve(tree)
        x = tree.body[0].vars[0]
        self.assertEqual([f.upvalues for f in funcs[1:]], [[x], [x]])

    def test_local_initialiser_sees_outer(self):
        tree = parse("local x = 1 do local x = x end")
        resolve(tree)
        inner = tree.body[1].block.body[0]
        self.assertIs(inner.exprs[0].var, tree.body[0].vars[0])

    def test_local_function_sees_itself(self):
        tree = parse("local function f() return f() end")
        resolve(tree)
        self.assertTrue(tree.body[0].var.captured)

    def test_repeat_condition_sees_body(self):
        tree = parse("repeat local done = true until done")
        resolve(tree)
        rep = tree.body[0]
        self.assertIs(rep.cond.var, rep.block.body[0].vars[0])

    def test_globals_resolve_to_none(self):
        tree = parse("print(x)")
        resolve(tree)
        self.assertIsNone(tree.body[0].call.func.var)


class NumberInferenceTests(unittest.TestCase):
    def nums(self, src):
        tree = parse(src)
        resolve(tree)
        return sorted(v.name for v in infer(tree))

    def test_numbers_and_loops(self):
        self.assertEqual(self.nums("local x = 0 for i = 1, 10 do x = x + i * 2 end local q = -x % 3"), ["i", "q", "x"])

    def test_non_numbers_excluded(self):
        src = "local y = 1 .. '' local z = 1 z = f() local w local c = 0 local g = function() c = c + 1 end"
        self.assertEqual(self.nums(src), [])

    def test_parameters_and_multi_values_excluded(self):
        # p only ever gets 1; q gets nil (no value), so only p is a number.
        self.assertEqual(self.nums("local function f(a) local b = a + 1 end local p, q = 1"), ["p"])


class EmitterTests(unittest.TestCase):
    def cs(self, src):
        return translate_source(src, "lua/test.lua")

    def body(self, src):
        """The main chunk's statements (Breen has no goto / do-while, so check none appear)."""
        out = self.cs(src)
        main = out.split("public sealed class F_")[-1]
        self.assertNotRegex(main, r"\bgoto\b")
        self.assertNotRegex(main, r"\bdo\s*\n")
        return main

    def test_no_lambdas(self):
        out = self.cs("local f = function(a) return function() return a end end")
        body = out.split("public override object Invoke1( object a0 )\n")[1].split("catch")[0]
        self.assertNotIn("=>", body)
        self.assertIn(": LuaFunction", out)

    def test_cells_only_for_captured(self):
        out = self.cs("local a = 1 local b = 'x' local f = function() return a end")
        self.assertIn("new LuaCell(", out)
        self.assertIn("object v_b_1 = ", out)

    def test_same_label_in_two_loops(self):
        main = self.body("for i=1,2 do goto c ::c:: end for i=1,2 do goto c ::c:: end")
        self.assertEqual(main.count("continue;"), 2)

    def test_forward_goto_wraps_and_breaks(self):
        main = self.body("if a then goto done end\nprint(1)\n::done::\nprint(2)")
        self.assertIn("while ( true )", main)
        self.assertIn("break;", main)

    def test_backward_goto_continues(self):
        main = self.body("local n = 0\n::again::\nn = n + 1\nif n < 3 then goto again end")
        self.assertIn("continue;", main)

    def test_goto_from_nested_loop_uses_exit_code(self):
        src = "for i=1,2 do for j=1,2 do goto next end ::next:: end"
        main = self.body(src)
        self.assertIn("int ex = 0;", self.cs(src))
        self.assertIn("ex = ", main)
        self.assertIn("if ( ex == ", main)

    def test_break_from_goto_wrapper(self):
        main = self.body("while true do if x then goto skip end break ::skip:: y() end")
        self.assertIn("ex = ", main)

    def test_repeat_with_continue_predeclares_locals(self):
        main = self.body("repeat local k = f() if k then continue end until k")
        self.assertIn("object v_k_0 = null;", main)
        self.assertIn("v_k_0 = ", main)

    def test_crossing_gotos_rejected(self):
        with self.assertRaises(EmitError):
            self.cs("goto b\n::a::\nx()\n::b::\ngoto a")

    def test_goto_without_label(self):
        with self.assertRaises(EmitError):
            self.cs("goto nowhere")

    def test_vararg_outside_vararg_function(self):
        with self.assertRaises(EmitError):
            self.cs("local function f() return ... end")
        self.cs("local function f(...) return ... end")
        self.cs("return ...")   # the main chunk is vararg

    def test_registers_chunk_instance(self):
        last = self.cs("x = 1").rstrip().splitlines()[-1]
        self.assertRegex(last, r"^LuaRegistry\.Add\( new C_[0-9a-f]{12}\(\) \);$")

    def test_elseif_keeps_line_in_condition(self):
        out = self.cs("if a then\nx=1\nelseif b then\nx=2\nend")
        self.assertIn("else if ( ( ln = 3 ) >= 0 &&", out)

    def test_number_locals_are_doubles(self):
        out = self.cs("local x = 0 for i = 1, 10 do x = x + i * 2 end print(x)")
        self.assertIn("double v_x_0 = 0.0d;", out)
        self.assertIn("double v_i_1 = ", out)
        self.assertIn("v_x_0 = ( v_x_0 + ( v_i_1 * 2.0d ) );", out)
        self.assertIn("(object)v_x_0", out)          # boxed only where an object is needed

    def test_number_inference_is_conservative(self):
        out = self.cs("local a = 1 a = f() local b local c = 1 local g = function() c = c + 1 end local d = 1 d = d .. ''")
        for name in ("v_a_0", "v_b_1", "v_d_4"):
            self.assertIn(f"object {name} = ", out)
        self.assertIn("var v_c_2 = new LuaCell(", out)

    def test_numeric_compare_and_index(self):
        out = self.cs("local t = {} for i = 1, 3 do if i % 2 == 0 then t[i] = i end end")
        self.assertIn("( LuaOps.ModNum( v_i_1, 2.0d ) == 0.0d )", out)
        self.assertIn("LuaOps.SetIndexNum( v_t_0, v_i_1, ", out)

    def test_call_forms(self):
        out = self.cs("function x() f() f(1) f(1, 2, 3) f(1, 2, 3, 4) f(g()) o:m() o:m(1, 2) o:m(1, 2, 3) local a, b = f() end")
        for form in (".Invoke0()", ".Invoke1(", ".Invoke3(", ".InvokeN( new object[]", ".InvokeN( LuaOps.All(",
                     "is LuaFunction cf", "LuaOps.Callable( t", "LuaOps.MethodTarget( t", "LuaOps.All( ( ( t"):
            self.assertIn(form, out)

    def test_globals_use_cached_slots(self):
        out = self.cs("function f() x = 1 print(x) end")
        self.assertIn("LuaSlot gs_0;", out)
        self.assertIn('env.SetGlobalSlot( gs_0 ??= env.G.SlotFor( "x" ), "x", ', out)
        self.assertIn('( ( gs_0 ??= env.G.SlotFor( "x" ) ).Value ?? env.GlobalMiss( "x" ) )', out)

    def test_main_chunk_code_is_compact(self):
        out = self.cs("print(x) for i = 1, 3 do print(i) end")
        self.assertIn('Fn( G( "print" ) ).Invoke1( G( "x" ) );', out)
        self.assertIn("is LuaFunction cf", out)          # in a loop: the fast form

    def test_big_main_chunk_is_split(self):
        lines = ["local a, n = {}, 1", "local function get() return a end", "local keep = 5"]
        lines += [f"sound.Add({{ name = 's{i}', level = {i}, k = keep }})" for i in range(400)]
        lines += ["if x then return 7 end", "a.b = get() n = n + keep print(n)"]
        out = self.cs("\n".join(lines))
        self.assertIn("lua/test.lua#parts", out)
        self.assertIn("\tLuaCell v_a_0;\n", out)         # top-level locals are fields: later parts use them
        self.assertIn("\t\t\tv_a_0 = new LuaCell( ", out)
        self.assertIn("\tdouble v_n_1;\n", out)
        self.assertIn("done = true;", out)
        self.assertNotIn("#parts", self.cs("print(1)"))
        self.assertNotIn("#parts", self.cs("\n".join(["goto e"] + lines[3:-2] + ["::e::"])))

    def test_string_keys_use_fast_helpers(self):
        out = self.cs("local t = {} t.a = 1 print(t.a, t[1], t[k])")
        self.assertIn('LuaOps.SetIndexStr( v_t_0, "a", ', out)
        self.assertIn('LuaOps.IndexStr( v_t_0, "a" )', out)
        self.assertIn("LuaOps.IndexNum( v_t_0, 1.0d )", out)
        self.assertIn("LuaOps.Index( v_t_0, ", out)

    def test_mixed_arithmetic_inline(self):
        out = self.cs("local function f(a) return a + 1, 2 * a end")
        self.assertIn("is double ad", out)
        self.assertIn("LuaOps.Add( t", out)          # slow path keeps metamethods

    def test_fixed_arity_entry_points(self):
        out = self.cs("local function f(a, b) return a end")
        self.assertIn("public override object Invoke2( object a0, object a1 )\n", out)
        self.assertIn("public override object Invoke1( object a0 ) => Invoke2( a0, null );", out)
        self.assertIn("public override object Invoke3( object a0, object a1, object a2 ) => Invoke2( a0, a1 );", out)
        vout = self.cs("local function f(...) return ... end")
        self.assertIn("public override object InvokeN( object[] args )\n", vout)
        self.assertIn("return LuaOps.Ret( va );", vout)

    def test_depth_check_uses_literal(self):
        # Breen won't compile a method that reads another script type's const.
        out = self.cs("local function f() end")
        self.assertIn("if ( ++LuaOps.S.Depth > 200 ) throw LuaOps.Overflow();", out)
        self.assertNotIn("LuaOps.MaxDepth", out)

    def test_module_call_switches_env(self):
        out = self.cs('local p = print\nmodule("m", package.seeall)\nfunction F() X = p end')
        self.assertIn("env = LuaOps.ModuleEnv( env );", out)
        self.assertIn("\tLuaEnv env;\n", out)                     # the main chunk's env is assignable
        self.assertEqual(out.count("readonly LuaEnv env;"), 1)    # nested functions keep theirs

    def test_define_baseclass_macro(self):
        # GMod preprocesses DEFINE_BASECLASS( x ) into: local BaseClass = baseclass.Get( x )
        out = self.cs('DEFINE_BASECLASS( "base_anim" )\nfunction F() return BaseClass end')
        self.assertNotIn("DEFINE_BASECLASS", out)
        self.assertIn("BaseClass", out)
        self.assertIn('"Get"', out)

    def test_cs_string_and_double(self):
        self.assertEqual(cs_string('a"\\\n\xe9\x01'), '"a\\"\\\\\\n\\u00e9\\u0001"')
        self.assertEqual(cs_double(1.0), "1.0d")
        self.assertEqual(cs_double(1e300), "1e+300d")
        self.assertEqual(cs_double(float("inf")), "( 1.0 / 0.0 )")     # no cross-type const (Breen)


if __name__ == "__main__":
    unittest.main()
