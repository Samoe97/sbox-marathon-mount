// Filmstrips of hits and deaths: one row each for sparks, shield, blood and gel (hit, then death), seven moments of it -> out/bursts.png
var dir = "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/"; var scene = Game.ActiveScene; var F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var t = typeof( Marathon.Game.HitBurst ); var ages = new[] { 0.01f, 0.04f, 0.08f, 0.14f, 0.22f, 0.34f, 0.5f }; var o = new List<string>();
var eye = scene.Camera.WorldTransform; var go = new GameObject( true, "burstcam" ); var cam = go.AddComponent<CameraComponent>(); cam.IsMainCamera = false; cam.FieldOfView = 40; cam.ZFar = 9000; var bmp = new Bitmap( 240, 240 ); int n = 0;
foreach ( var kind in Enum.GetValues<Marathon.Game.HitKind>() ) foreach ( bool death in new[] { false, true } )
{
	var at = eye.Position + eye.Rotation.Forward * (death ? 190 : 75); t.GetMethod( "Show", F ).Invoke( null, new object[] { scene, at, -eye.Rotation.Forward + Vector3.Up * 0.5f, kind, death } );
	var b = scene.GetAllComponents<Marathon.Game.HitBurst>().Last(); float life = (float)t.GetField( "life", F ).GetValue( b );
	for ( int i = 0; i < ages.Length; i++ ) { if ( b.IsValid() ) t.GetField( "age", F ).SetValue( b, MathF.Min( ages[i], life * 0.95f ) ); await GameTask.DelayRealtimeSeconds( 0.03f ); go.WorldTransform = scene.Camera.WorldTransform; cam.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( $"{dir}burst_{n}_{i}.png", bmp.ToPng() ); }
	if ( b.IsValid() ) b.GameObject.Destroy(); n++; o.Add( $"{kind} {death} life {life:0.00}" );
}
go.Destroy(); return string.Join( "\n", o );
