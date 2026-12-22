// jets-play: drops thinking robots from the air, hurts them, kills one, and logs their jets. Picture of the drop: out/jets_play.png
var scene = Game.ActiveScene; var o = new List<string>(); var at = new Vector3( 0, 0, 6000 );
foreach ( var g in scene.GetAllObjects( true ).Where( x => x.Name == "arena" ).ToArray() ) g.Destroy();
var floor = new GameObject( true, "arena" ); floor.WorldPosition = at - Vector3.Up * 20; var bc = floor.AddComponent<BoxCollider>(); bc.Scale = new Vector3( 3000, 3000, 40 ); bc.Static = true; var look = new GameObject( floor, true, "look" ); var mr = look.AddComponent<ModelRenderer>(); mr.Model = Model.Cube; look.LocalScale = new Vector3( 60, 60, 0.8f ); mr.Tint = new Color( 0.1f, 0.11f, 0.12f );
var player = scene.GetAllComponents<BaseInventoryComponent>().First().GameObject.Root; player.WorldPosition = at + new Vector3( -500, 0, 5 ); player.Transform.ClearInterpolation();
scene.NavMesh.IsEnabled = true; scene.NavMesh.Generate( scene.PhysicsWorld ); for ( int q = 0; q < 200 && scene.NavMesh.IsGenerating; q++ ) await Task.Delay( 30 );
var made = new List<Marathon.Game.MarathonEnemy>(); var kinds = new[] { "grenadier", "ghost", "scout", "recruit", "assault" }; int i = 0;
foreach ( var k in kinds ) { var p = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{k}.prefab" ); made.Add( GameObject.Clone( p, new Transform( at + new Vector3( 100, (i++ - 2) * 90, 350 ), Rotation.FromYaw( 180 ) ) ).GetComponent<Marathon.Game.MarathonEnemy>() ); }
var cg = new GameObject( true, "jetcam" ); var cam = cg.AddComponent<CameraComponent>(); cam.IsMainCamera = false; cam.FieldOfView = 70; cam.ZFar = 9000; cg.WorldPosition = at + new Vector3( 330, 260, 90 ); var bmp = new Bitmap( 1400, 800 ); bool shot = false;
var F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
float t0 = Time.Now, next = 0, hurt = 2.5f; var most = new float[made.Count]; int frames = 0; bool killed = false; float dodgeBurn = 0; int dodges = 0;
while ( Time.Now - t0 < 14 )
{
	float t = Time.Now - t0; frames++;
	if ( t > hurt && t < 10 ) { hurt += 0.6f; foreach ( var e in made ) if ( e.IsValid() && e.Health > 0 ) { e.Health = e.MaxHealth; ((Component.IDamageable)e).OnDamage( new DamageInfo { Damage = 3, Attacker = player, Weapon = player, Position = e.WorldPosition + Vector3.Up * 45, Origin = player.WorldPosition } ); } }
	if ( t > 11 && !killed ) { killed = true; ((Component.IDamageable)made[0]).OnDamage( new DamageInfo { Damage = 99999, Attacker = player, Weapon = player, Position = made[0].WorldPosition, Origin = player.WorldPosition } ); }
	foreach ( var e in made ) if ( e.IsValid() && e.Body.IsValid() && e.Body.Action is 0x80A62E78 or 0x80A62EAD or 0x80A62EFD or 0x80A62EDA or 0x80A62FB6 or 0x80A62F24 ) { dodgeBurn = MathF.Max( dodgeBurn, e.Body.JetsBurning ); dodges++; }
	if ( t >= next ) { next += t < 3 ? 0.25f : 1f; o.Add( $"{t:0.0} " + string.Join( " | ", made.Select( e => !e.IsValid() || !e.Body.IsValid() ? "gone" : $"{e.Kind} z{e.WorldPosition.z - at.z:0} air{(e.Body.Airborne ? 1 : 0)} act{e.Body.Action:X} jets {e.Body.JetsBurning:0.00}" ) ) ); }
	if ( !shot && t > 0.55f ) { shot = true; cg.WorldRotation = Rotation.LookAt( made[0].WorldPosition.WithY( 0 ) + Vector3.Up * 30 - cg.WorldPosition ); cam.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/jets_play.png", bmp.ToPng() ); }
	await GameTask.DelayRealtime( 1 );
}
foreach ( var e in made ) if ( e.IsValid() ) e.GameObject.Destroy(); cg.Destroy(); floor.Destroy();
o.Add( $"dodge frames {dodges}, hardest burn in a dodge {dodgeBurn:0.00}, frames {frames}" ); return string.Join( "\n", o );
