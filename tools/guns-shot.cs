// guns-shot: close pictures of gun models from the side, lit from the front. out/guns-shot.txt: hex model tags; picture out/guns_shot.png (4 across)
var tags = System.IO.File.ReadAllText( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/guns-shot.txt" ).Split( new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries );
var scene = Game.ActiveScene; var o = new List<string>(); int W = 620, H = 330, across = 4; var sheet = new Bitmap( W * across, H * ((tags.Length + across - 1) / across) ); var one = new Bitmap( W, H );
var cg = new GameObject( true, "gunscam" ); var cam = cg.AddComponent<CameraComponent>(); cam.IsMainCamera = false; cam.FieldOfView = 30; cam.ZFar = 3000; cam.BackgroundColor = new Color( 0.35f, 0.4f, 0.45f );
for ( int i = 0; i < tags.Length; i++ )
{
	var line = System.IO.File.ReadLines( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/gear.txt" ).FirstOrDefault( x => x.StartsWith( tags[i] ) ); if ( line is null ) { o.Add( tags[i] + " unknown" ); continue; } var path = $"mount://marathon/weapons/{line[9..]}/{tags[i]}.vmdl"; var m = await ResourceLibrary.LoadAsync<Model>( path );
	if ( m is null || m.IsError ) { o.Add( tags[i] + " not loaded" ); continue; }
	var g = new GameObject( true, "gunsshot" ); g.WorldPosition = new Vector3( 0, 0, 12000 ); var r = g.AddComponent<ModelRenderer>(); r.Model = m; await GameTask.DelayRealtimeSeconds( 1.5f );
	var b = m.Bounds; var c = g.WorldPosition + b.Center; var dir = new Vector3( 0.25f, b.Size.y < b.Size.x ? 1 : 0.25f, 0.25f ).Normal; cg.WorldPosition = c + dir * MathF.Max( b.Size.Length * 1.75f, 10 ); cg.WorldRotation = Rotation.LookAt( -dir ); cam.RenderToBitmap( one );
	sheet.DrawBitmap( one, new Rect( i % across * W, i / across * H, W, H ) ); o.Add( $"{tags[i]} {path} mats {m.Materials.Length}" ); g.Destroy();
}
cg.Destroy(); System.IO.File.WriteAllBytes( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/guns_shot.png", sheet.ToPng() ); return string.Join( "\n", o );
