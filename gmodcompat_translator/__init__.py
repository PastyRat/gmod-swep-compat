"""
GLua -> C# script translator for the gmod_compat s&box addon.

Pipeline: lexer -> parser (AST) -> scope analysis -> C# emitter.

Lua strings are byte strings. Everywhere in the translator (and in the generated code and the
runtime) a Lua string is a Python/C# string whose characters are single bytes (0-255), so
source files are decoded as latin-1 and `#s`, string.byte and friends keep GMod's byte semantics.
"""

__version__ = "0.1.6"
