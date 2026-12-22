// jets: flies each robot named in out/jets.txt upwards and photographs its jets. Lines: kind view-yaw distance(in) sideways(m/s) [clip seconds]. Pictures: out/jet_NN.png
var o = "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/"; var scene = Game.ActiveScene; var said = new System.Text.StringBuilder(); int n = 0; var seen = new HashSet<string>(); var bmp = new Bitmap( 700, 800 );
foreach ( var line in System.IO.File.ReadAllText( o + "jets.txt" ).Trim().Split( '\n' ) )
{
	var p = line.Trim().Split( ' ' ); float F( int i ) => float.Parse( p[i], System.Globalization.CultureInfo.InvariantCulture );
	var prefab = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{p[0]}.prefab" ); var root = GameObject.Clone( prefab, new CloneConfig { StartEnabled = false } );
	var body = root.Children.First( x => x.Name == "body" ); var size = body.LocalScale; body.SetParent( null ); body.LocalScale = size; root.Destroy(); body.WorldPosition = new Vector3( 0, 0, 3000 ); body.WorldRotation = Rotation.Identity; body.Enabled = true; if ( seen.Add( p[0] ) ) await GameTask.DelaySeconds( 1.5f );
	var a = body.Components.Get<Marathon.Game.EnemyAnimator>(); a.Mood = 2; if ( p.Length > 4 ) { a.Play( Convert.ToUInt32( p[4], 16 ) ); } else a.Airborne = true; float until = p.Length > 5 ? F( 5 ) : 1.5f;
	var go = new GameObject( true, "jetcam" ); var c = go.AddComponent<CameraComponent>(); c.IsMainCamera = false; c.FieldOfView = 50; c.BackgroundColor = new Color( 0.12f, 0.14f, 0.17f ); c.ZFar = 4000;
	for ( float t = 0; t < until; t += Time.Delta ) { body.WorldPosition += new Vector3( 0, F( 3 ), 0 ) * 39.37f * Time.Delta; await GameTask.DelayRealtime( 1 ); }
	var r = Rotation.From( 8, F( 1 ), 0 ); go.WorldPosition = body.WorldPosition + Vector3.Up * 28 - r.Forward * F( 2 ); go.WorldRotation = r;
	c.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( $"{o}jet_{n++:00}.png", bmp.ToPng() );
	var e = a.GetType().GetField( "jets", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance ).GetValue( a );
	said.AppendLine( $"{line.Trim()}: burning {a.JetsBurning:0.00}" );
	foreach ( var j in (System.Collections.IEnumerable)e.GetType().GetField( "jets", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance ).GetValue( e ) )
	{
		var t = j.GetType(); object nz = t.GetField( "Nozzle" ).GetValue( j ); T G<T>( string s ) => (T)nz.GetType().GetProperty( s ).GetValue( nz ); var z = (Name: G<uint>( "Name" ), Bone: G<int>( "Bone" ), Emitter: G<Marathon.Formats.TigerEmitter>( "Emitter" )); var alive = (List<Marathon.Formats.TigerEmitter.Particle>)t.GetField( "Alive" ).GetValue( j );
		said.AppendLine( $"  {z.Name:X8} bone {z.Bone} at {(((Transform)t.GetField( "Point" ).GetValue( j )).Position - body.WorldPosition) / 39.37f:0.00} along {string.Join( " ", alive.Take( 1 ).Select( q => ((Transform)t.GetField( "Point" ).GetValue( j )).Rotation * z.Emitter.Where( q ).Along ) ):0.00} {(z.Emitter.Single ? "ring" : "flame")} rate {z.Emitter.Rate:0.0} unknown {z.Emitter.Unknown} " + string.Join( " | ", alive.Take( 2 ).Select( q => z.Emitter.Single ? $"{q.Lifetime:0.00}s 3{q.In( 3 ):0.00} 4{q.In( 4 ):0.00} 0{q.In( 0 ):0.00}" : $"{q.Lifetime:0.00}s 5{q.In( 5 ):0.00} 7{q.In( 7 ):0.00} 8{q.In( 8 ):0.00} 9{q.In( 9 ):0.000} b {q.In( 10 ).X:0.0}" ) ) );
	}
	go.Destroy(); body.Destroy();
}
return said.ToString();
