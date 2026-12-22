// npcs-shot: pictures of the row npcs.cs made. out/npcs-shot.txt: name speed(in/s) direction aim-pitch aim-yaw view-yaw
var scene = Game.ActiveScene; var a = System.IO.File.ReadAllText( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/npcs-shot.txt" ).Trim().Split( '\n' ); var bmp = new Bitmap( 1500, 500 );
var bodies = scene.GetAllObjects( true ).Where( x => x.Name == "npcshot" ).Select( x => x.Components.Get<Marathon.Game.EnemyAnimator>() ).ToArray();
int mood = 0;
foreach ( var line in a )
{
	var p = line.Trim().Split( ' ' ); float F( int i ) => float.Parse( p[i], System.Globalization.CultureInfo.InvariantCulture );
	foreach ( var b in bodies )
	{
		var dir = b.WorldRotation * Rotation.FromYaw( F( 2 ) ).Forward; b.Mood = mood; b.Velocity = dir * F( 1 ) * (F( 1 ) > 10 ? 1 : 1);
		b.AimAt = p[3] == "x" ? null : b.WorldPosition + Vector3.Up * 60 + (b.WorldRotation * Rotation.From( -F( 3 ), F( 4 ), 0 )).Forward * 1000;
	}
	mood = Math.Min( mood + 1, 2 ); await GameTask.DelaySeconds( 1.2f );
	var go = new GameObject( true, "npccam" ); var c = go.AddComponent<CameraComponent>(); c.IsMainCamera = false; c.FieldOfView = 60; c.BackgroundColor = new Color( 0.3f, 0.35f, 0.4f ); c.ZFar = 2000;
	float wide = bodies.Length * 75f; var r = Rotation.FromYaw( F( 5 ) ); go.WorldPosition = new Vector3( 0, 0, 3042 ) - r.Forward * MathF.Max( wide * 0.62f, 200 ); go.WorldRotation = r;
	c.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( $"C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/npc_{p[0]}.png", bmp.ToPng() ); go.Destroy();
}
return "ok";
