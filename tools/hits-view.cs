// hits-view.cs : a recruit, a runner and a husk in front of the player, hit and then killed; pictures as the player sees them, right after each -> out/hits-view.png (hit left, kill right)
var scene = Game.ActiveScene; var o = new List<string>(); foreach ( var e in scene.GetAllComponents<Marathon.Game.MarathonEnemy>().ToArray() ) e.GameObject.Destroy();
var cam = scene.Camera; var at = cam.WorldPosition; var r = Rotation.FromYaw( cam.WorldRotation.Yaw() ); int n = 0; var ply = scene.GetAllComponents<PlayerController>().First( x => !x.IsProxy ).GameObject; var all = new List<Marathon.Game.MarathonEnemy>();
foreach ( var k in new[] { "recruit", "runner_80abedd4", "husk" } ) { var p = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{k}.prefab" ); var g = GameObject.Clone( p, new Transform( at + r.Forward * 170 + r.Left * (70 - 70 * n++) - Vector3.Up * 40, r * Rotation.FromYaw( 180 ) ) ); all.Add( g.GetComponentInChildren<Marathon.Game.MarathonEnemy>( true ) ); }
await Task.Delay( 500 ); var sheet = new Bitmap( 1600, 450 ); var bmp = new Bitmap( 800, 450 );
int Bursts() => scene.GetAllComponents<Marathon.Game.HitBurst>().Count();
foreach ( var (damage, shot) in new[] { (4f, 0), (5000f, 1) } )
{
	foreach ( var e in all.Where( x => x.IsValid() ) ) { int was = Bursts(); float hp = e.Health; var to = e.WorldPosition + Vector3.Up * 45; (e as Component.IDamageable).OnDamage( new DamageInfo( damage, ply, ply ) { Origin = at, Position = to + (at - to).Normal * 10 } ); await Task.Delay( 5 ); o.Add( $"{e.GameObject.Name} {damage}: health {hp} -> {e.Health}, bursts {was} -> {Bursts()}" ); }
	await Task.Delay( 30 ); cam.RenderToBitmap( bmp ); sheet.DrawBitmap( bmp, new Rect( shot * 800, 0, 800, 450 ) );
}
System.IO.File.WriteAllBytes( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/hits-view.png", sheet.ToPng() ); return string.Join( "\n", o );
