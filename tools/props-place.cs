var scene = Game.ActiveScene; foreach ( var g in scene.GetAllObjects( false ).Where( x => x.Name == "gridprop" ).ToArray() ) g.Destroy();
var a = System.IO.File.ReadAllText( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/grid.txt" ).Split( ' ' ); int off = int.Parse( a[0] ); var pat = a[1].Trim();
var all = Sandbox.Mounting.Directory.Get( "marathon" ).GetAll( Sandbox.Mounting.ResourceType.Model ).Where( x => !x.Flags.Contains( Sandbox.Mounting.ResourceFlags.DeveloperOnly ) && System.Text.RegularExpressions.Regex.IsMatch( x.Path, pat ) ).ToArray();
int step = Math.Max( 1, all.Length / 48 ); var o = new List<string>(); int n = 0;
for ( int i = off; i < all.Length && n < 48; i += step, n++ )
{
	var m = Model.Load( all[i].Path ); if ( m is null || m.IsError ) { o.Add( $"{n} BAD {all[i].Path}" ); continue; }
	var go = new GameObject( true, "gridprop" ); var r = go.AddComponent<ModelRenderer>(); r.Model = m; var b = m.RenderBounds; bool few = all.Length <= 6; float s = (few ? 120f : 44f) / MathF.Max( 0.01f, b.Size.Length ); go.WorldScale = s; go.WorldRotation = Rotation.FromYaw( 35 );
	go.WorldPosition = (few ? new Vector3( 0, (n % 3 - 1) * -128, 3000 + (0.5f - n / 3) * 120 ) : new Vector3( 0, (n % 8 - 3.5f) * -48, 3000 + (2.5f - n / 8) * 40 )) - go.WorldRotation * (b.Center * s); o.Add( $"{n} {all[i].Path[17..]} {b.Size.Length:0}" );
}
return $"{all.Length}\n" + string.Join( "\n", o );
