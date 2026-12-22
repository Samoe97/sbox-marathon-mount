// Whether models keep their materials: loads guns and props without reading Model.Materials (reading it holds them), collects, then counts the ones that were emptied.
var m = Sandbox.Mounting.Directory.Get( "marathon" ); var all = m.GetAll( Sandbox.Mounting.ResourceType.Model ).Where( x => x.Path.Contains( "/gear/sr_gear" ) || x.Path.Contains( "/enemies/" ) ).ToArray(); var pick = all.Where( ( x, i ) => i % 11 == 6 || x.Path.Contains( "/enemies/" ) ).Take( 60 ).ToArray();
var held = new GameObject( true, "keep" ); held.WorldPosition = new Vector3( 0, 0, 9000 ); int k = 0; var shown = new HashSet<int>();
foreach ( var x in pick ) { var md = Model.Load( x.Path ); if ( k++ % 2 == 0 ) { var g = new GameObject( held, true, "k" ); g.AddComponent<ModelRenderer>().Model = md; } }
for ( int i = 0; i < 4; i++ ) { GC.Collect(); GC.WaitForPendingFinalizers(); await Task.Delay( 300 ); }
var bad = pick.Select( ( x, i ) => (i, Lost: Model.Load( x.Path ).Materials.Any( z => z.GetTexture( "Color" ) is null )) ).Where( x => x.Lost ).ToArray(); held.Destroy();
return $"{pick.Length} models; emptied: {bad.Count( x => x.i % 2 == 0 )} of those in the scene, {bad.Count( x => x.i % 2 == 1 )} of those only loaded";
