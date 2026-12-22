// Filmstrips of enemy clips. out/npcs-clips.txt: "kind tag tag ..." -> out/npcs_clips.png, one row a clip, eight moments of it. tools/npcs-clips.sh labels them.
var dir = "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/"; var scene = Game.ActiveScene; var a = System.IO.File.ReadAllText( dir + "npcs-clips.txt" ).Trim().Split( ' ' );
var prefab = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{a[0]}.prefab" ); var bodies = new List<Marathon.Game.EnemyAnimator>(); var F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
for ( int i = 0; i < 8; i++ ) { var root = GameObject.Clone( prefab, new CloneConfig { StartEnabled = false } ); var body = root.Children.First( x => x.Name == "body" ); body.SetParent( null ); root.Destroy(); body.WorldPosition = new Vector3( 0, (i - 3.5f) * -80, 4000 ); body.WorldRotation = Rotation.FromYaw( 220 ); body.Name = "npcclip"; body.Enabled = true; bodies.Add( body.Components.Get<Marathon.Game.EnemyAnimator>() ); }
var go = new GameObject( true, "npccam" ); var cam = go.AddComponent<CameraComponent>(); cam.IsMainCamera = false; cam.FieldOfView = 60; cam.ZFar = 3000; go.WorldPosition = new Vector3( -560, 0, 4042 ); var bmp = new Bitmap( 1600, 260 ); await GameTask.DelaySeconds( 0.4f );
var time = typeof( Marathon.Game.EnemyAnimator ).GetProperty( "ActionTime" ); int row = 0;
foreach ( var t in a.Skip( 1 ) )
{
	uint tag = Convert.ToUInt32( t, 16 ); for ( int i = 0; i < 8; i++ ) { float d = bodies[i].Play( tag, 0.0001f, 0, 0, true ); time.SetValue( bodies[i], d * 0.0001f * i / 7f ); }
	await GameTask.DelaySeconds( 0.06f ); cam.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( $"{dir}clip_{row++:00}.png", bmp.ToPng() );
}
go.Destroy(); foreach ( var b in bodies ) b.GameObject.Destroy(); return $"{row} rows";
