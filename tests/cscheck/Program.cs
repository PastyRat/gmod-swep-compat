// Compiles each generated file (as a C# script, so the top-level registration statement is
// allowed) together with the runtime contract, and prints every error.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

if ( args.Length < 1 )
{
	Console.WriteLine( "usage: cscheck <folder of generated .csx files> [contract.cs]" );
	return 2;
}

var folder = args[0];
var contractPath = args.Length > 1 ? args[1]
	: Path.Combine( AppContext.BaseDirectory, "..", "..", "..", "..", "..", "gmodcompat_translator", "runtime_contract.cs" );
var contractText = File.ReadAllText( contractPath );

var refs = new List<MetadataReference>();
foreach ( var dll in new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "System.Collections.dll" } )
	refs.Add( MetadataReference.CreateFromFile( Path.Combine( Path.GetDirectoryName( typeof( object ).Assembly.Location )!, dll ) ) );

var scriptOptions = CSharpParseOptions.Default.WithKind( SourceCodeKind.Script ).WithLanguageVersion( LanguageVersion.Latest );
// The contract goes first as part of the same script submission, so generated classes can derive from it.
int files = 0, failed = 0, errors = 0;
var kinds = new Dictionary<string, int>();
foreach ( var path in Directory.EnumerateFiles( folder, "*.csx", SearchOption.AllDirectories ) )
{
	files++;
	var text = "using System;\n" + contractText.Replace( "using System;", "" ) + "\n" + File.ReadAllText( path );
	var tree = CSharpSyntaxTree.ParseText( text, scriptOptions, path );
	var comp = CSharpCompilation.CreateScriptCompilation( "check", tree, refs,
		new CSharpCompilationOptions( OutputKind.DynamicallyLinkedLibrary ) );
	var diags = comp.GetDiagnostics().Where( d => d.Severity == DiagnosticSeverity.Error ).ToList();
	if ( diags.Count == 0 ) continue;
	failed++;
	errors += diags.Count;
	foreach ( var d in diags.Take( 3 ) )
	{
		var key = d.Id + " " + d.GetMessage().Split( '\'' )[0];
		kinds[key] = kinds.GetValueOrDefault( key ) + 1;
		if ( failed <= 15 ) Console.WriteLine( $"{Path.GetFileName( path )}: {d}" );
	}
}
Console.WriteLine( $"checked {files} files: {files - failed} compile cleanly, {failed} with errors ({errors} errors)" );
foreach ( var kv in kinds.OrderByDescending( k => k.Value ).Take( 20 ) )
	Console.WriteLine( $"  {kv.Value,6}  {kv.Key}" );
return failed == 0 ? 0 : 1;
