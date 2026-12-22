"""
Entry points: translate a Lua source string or a parsed tree to C# script text.

    python -m gmodcompat_translator path/to/file.lua [chunk name]   prints the C#
"""

import sys

from .emit_csharp import FileEmitter
from .parser import parse


def translate_file(tree, chunk_name):
    """C# source for an already-parsed file. The tree is annotated in place."""
    return FileEmitter(chunk_name).emit(tree)


def translate_source(source, chunk_name):
    """C# source for Lua source text (a latin-1 decoded string; see __init__)."""
    return translate_file(parse(source, chunk_name), chunk_name)


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    path = argv[1]
    chunk = argv[2] if len(argv) > 2 else path.replace("\\\\", "/")
    with open(path, "rb") as f:
        text = f.read().decode("latin-1")
    sys.stdout.write(translate_source(text, chunk))
    return 0
