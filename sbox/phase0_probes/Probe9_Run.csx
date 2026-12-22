//
// Phase 0 probe runner. Files run their top-level statements in filename order after all
// definitions publish, so this file (Probe9) runs last. Each probe is called separately so a
// failing file only loses its own results.
//

GmcProbe.Lines.Clear();
GmcProbe.Check( "probe: language", () => { ProbeLanguage.Run(); return "ran"; } );
GmcProbe.Check( "probe: engine", () => { ProbeEngine.Run(); return "ran"; } );
GmcProbe.Check( "probe: reflection", () => { ProbeReflection.Run(); return "ran"; } );
GmcProbe.Check( "probe: regex", () => { ProbeRegex.Run(); return "ran"; } );
GmcProbe.Check( "probe: file", () => { ProbeFile.Run(); return "ran"; } );
GmcProbe.Check( "probe: typename", () => { ProbeTypeName.Run(); return "ran"; } );
GmcProbe.Check( "probe: span", () => { ProbeSpan.Run(); return "ran"; } );
GmcProbe.Check( "probe: interface", () => { ProbeInterface.Run(); return "ran"; } );
GmcProbe.Check( "probe: abstract", () => { ProbeAbstract.Run(); return "ran"; } );
GmcProbe.Check( "probe: generic", () => { ProbeGeneric.Run(); return "ran"; } );
Log.Info( "[gmodcompat probe]\n" + GmcProbe.Report() );
GmcProbe.Lines.Clear();
GmcProbe.Check( "probe: perf", () => { ProbePerf.Run(); return "ran"; } );
Log.Info( "[gmodcompat probe perf]\n" + GmcProbe.Report() );
GmcProbe.Check( "probe: virtual", () => { ProbeVirtual.Run(); return "ran"; } );
GmcProbe.Check( "probe: async", () => { ProbeAsync.Run(); return "started"; } );
