// Drops enemies round the player on a flat arena high above the map and logs what they do. out/fight.txt: seconds, then the kinds.
var dir = "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/"; var scene = Game.ActiveScene; var a = System.IO.File.ReadAllText( dir + "fight.txt" ).Trim().Split( ' ' ); var o = new List<string>();
foreach ( var e in scene.GetAllComponents<Marathon.Game.MarathonEnemy>().ToArray() ) e.GameObject.Destroy(); foreach ( var g in scene.GetAllObjects( true ).Where( x => x.Name == "arena" ).ToArray() ) g.Destroy();
var at = new Vector3( 0, 0, 6000 );
void Box( Vector3 p, Vector3 size ) { var g = new GameObject( true, "arena" ); g.WorldPosition = at + p; var c = g.AddComponent<BoxCollider>(); c.Scale = size; c.Static = true; var r = g.AddComponent<ModelRenderer>(); r.Model = Model.Cube; g.WorldScale = 1; var v = new GameObject( g, true, "look" ); r.Destroy(); var vr = v.AddComponent<ModelRenderer>(); vr.Model = Model.Cube; v.LocalScale = size / 50f; vr.Tint = new Color( 0.1f, 0.11f, 0.12f ); }
Box( new Vector3( 0, 0, -20 ), new Vector3( 3600, 3600, 40 ) ); foreach ( var (x, y) in new[] { (500, 300), (500, -350), (900, 0), (-500, 400), (-600, -300), (100, 900), (0, -900), (1200, 700), (1200, -700) } ) Box( new Vector3( x, y, 40 ), new Vector3( 60, 220, 80 ) );
var player = scene.GetAllComponents<BaseInventoryComponent>().First().GameObject.Root; player.WorldPosition = at + Vector3.Up * 5; player.Transform.ClearInterpolation();
scene.NavMesh.IsEnabled = true; var built = scene.NavMesh.Generate( scene.PhysicsWorld ); for ( int q = 0; q < 200 && scene.NavMesh.IsGenerating; q++ ) await Task.Delay( 50 ); o.Add( $"nav {scene.NavMesh.IsEnabled} point {scene.NavMesh.GetClosestPoint( at + new Vector3( 800, 200, 0 ), 100 )}" );
var made = new List<Marathon.Game.MarathonEnemy>(); int i = 0;
float hurt = a[1].ToFloat(), nextHurt = 1.5f; // out/fight.txt: seconds, damage a hit (two a second), kinds
foreach ( var k in a.Skip( 2 ) ) { var p = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{k}.prefab" ); if ( p is null ) { o.Add( k + " no prefab" ); continue; } var yaw = i++ * 47f; var g = GameObject.Clone( p, new Transform( at + Rotation.FromYaw( yaw ).Forward * (k == "tick" ? 480 : 750), Rotation.FromYaw( yaw + 180 ) ) ); made.Add( g.GetComponent<Marathon.Game.MarathonEnemy>() ); }
var hp = player.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).First( c => c.GetType().Name == "Player" ); var hpp = hp.GetType().GetProperty( "Health" );
float end = a[0].ToFloat(), t0 = Time.Now, next = 0; int shot = 0; var cg = new GameObject( true, "npccam" ); var cam = cg.AddComponent<CameraComponent>(); cam.IsMainCamera = false; cam.FieldOfView = 80; cam.ZFar = 9000; cg.WorldPosition = at + new Vector3( -520, -420, 380 ); cg.WorldRotation = Rotation.LookAt( at + Vector3.Up * 20 - cg.WorldPosition ); var bmp = new Bitmap( 1200, 600 );
var FF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var tf = typeof( Marathon.Game.MarathonEnemy ).GetField( "target", FF );
float lost = 0; while ( Time.Now - t0 < end )
{
	float h = Convert.ToSingle( hpp.GetValue( hp ) ); if ( h < 60 ) { lost += 100 - h; hpp.SetValue( hp, Convert.ChangeType( 100f, hpp.PropertyType ) ); }
	if ( hurt > 0 && Time.Now - t0 > nextHurt ) { nextHurt += 0.5f; foreach ( var e in made ) if ( e.IsValid() && e.Health > 0 ) ((Component.IDamageable)e).OnDamage( new DamageInfo { Damage = hurt, Attacker = player, Weapon = player, Position = e.WorldPosition + Vector3.Up * 45, Origin = player.WorldPosition } ); }
	if ( Time.Now - t0 >= next )
	{
		o.Add( $"{Time.Now - t0:0.0} taken {lost + 100 - Convert.ToSingle( hpp.GetValue( hp ) ):0} " + string.Join( " | ", made.Select( e => !e.IsValid() ? "gone" : $"{e.Kind} d{e.WorldPosition.Distance( player.WorldPosition ) / 39.37f:0.0}m z{e.WorldPosition.z - at.z:0} v{e.Body.Velocity.Length:0} mood{e.Body.Mood} aim{(e.Body.AimAt.HasValue ? 1 : 0)} act{e.Body.Action:X} hp{e.Health:0}+{e.Shield:0} t{(((GameObject)tf.GetValue( e )).IsValid() ? 1 : 0)}" ) ) );
		cam.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( $"{dir}fight_{a[2]}_{shot++ % 8}.png", bmp.ToPng() ); next += end / 8;
	}
	await Task.Delay( 30 );
}
cg.Destroy(); return string.Join( "\n", o );
