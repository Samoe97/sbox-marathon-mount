var sw = System.Diagnostics.Stopwatch.StartNew(); var m = Sandbox.Mounting.Directory.Get( "marathon" ); var o = new List<string>();
var all = m.GetAll( Sandbox.Mounting.ResourceType.Model ).ToArray();
var w = all.Where( x => x.Path.Contains( "/weapons/" ) ).Take( 40 ).ToArray(); var g = all.Where( x => x.Path.Contains( "/gear/" ) ).ToArray(); g = g.Where( ( x, i ) => i % Math.Max( 1, g.Length / 120 ) == 7 ).Take( 120 ).ToArray();
var keep = new List<Model>(); long t0 = sw.ElapsedMilliseconds;
foreach ( var x in w ) keep.Add( Model.Load( x.Path ) ); long t1 = sw.ElapsedMilliseconds;
foreach ( var x in g ) { keep.Add( Model.Load( x.Path ) ); if ( sw.ElapsedMilliseconds > 40000 ) break; } long t2 = sw.ElapsedMilliseconds;
long bytes = 0; int n = 0; var seen = new HashSet<Texture>(); 
return $"{all.Length} models listed; {w.Length} weapons {t1 - t0} ms; {keep.Count - w.Length} props {t2 - t1} ms; managed heap {GC.GetTotalMemory( false ) >> 20} MB";
