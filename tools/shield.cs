// shield: shoots an assault trooper and a commander through the engine's own hitbox traces, on the sheet, on its weak
// point, from the side and from behind, and says what each hit did. Pictures: out/shield_<n>.png
var scene = Game.ActiveScene; var o = new List<string>(); var at = new Vector3( 0, 0, 7000 );
foreach ( var g in scene.GetAllObjects( true ).Where( x => x.Name is "arena" or "jetcam" ).ToArray() ) g.Destroy();
var floor = new GameObject( true, "arena" ); floor.WorldPosition = at - Vector3.Up * 20; var bc = floor.AddComponent<BoxCollider>(); bc.Scale = new Vector3( 3000, 3000, 40 ); bc.Static = true; var look = new GameObject( floor, true, "look" ); var mr = look.AddComponent<ModelRenderer>(); mr.Model = Model.Cube; look.LocalScale = new Vector3( 60, 60, 0.8f ); mr.Tint = new Color( 0.1f, 0.11f, 0.12f );
var player = scene.GetAllComponents<BaseInventoryComponent>().First().GameObject.Root;
var cg = new GameObject( true, "jetcam" ); var cam = cg.AddComponent<CameraComponent>(); cam.IsMainCamera = false; cam.FieldOfView = 60; cam.ZFar = 9000; cam.BackgroundColor = new Color( 0.3f, 0.35f, 0.4f ); var bmp = new Bitmap( 1000, 800 ); int shot = 0;
var weakAt = new Vector3( 34.57f, -6.38f, 45.16f ); // body space, inches
foreach ( var kind in new[] { "assault", "assault_cmdr" } )
{
	var p = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{kind}.prefab" );
	Marathon.Game.MarathonEnemy e = null;
	async Task Fresh() { if ( e.IsValid() ) e.GameObject.Destroy(); e = GameObject.Clone( p, new Transform( at ) ).GetComponent<Marathon.Game.MarathonEnemy>(); await GameTask.DelayRealtimeSeconds( 0.7f ); }
	void Picture( float yaw, float up = 60, float far = 130 ) { var mid = e.WorldPosition + Vector3.Up * 45; cg.WorldPosition = mid + (e.WorldRotation * Rotation.FromYaw( yaw )).Forward * far + Vector3.Up * (up - 45); cg.WorldRotation = Rotation.LookAt( mid - cg.WorldPosition ); cam.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( $"C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/shield_{shot++}.png", bmp.ToPng() ); }
	string Shoot( string what, Vector3 from, Vector3 to, float damage, bool blast = false )
	{
		float b = e.Barrier, h = e.Health, s = e.Shield; var tr = scene.Trace.Ray( from, from + (to - from).Normal * 600 ).WithoutTags( "playercontroller", "trigger", "playerclip" ).IgnoreGameObjectHierarchy( player ).UseHitboxes().Run();
		var hit = new DamageInfo { Damage = damage, Attacker = player, Weapon = player, Origin = from, Position = tr.HitPosition };
		if ( blast ) hit.Tags = new TagSet { kind == "assault" ? "explosion" : "marathon_blast" }; else hit.Hitbox = tr.Hitbox;
		var by = blast ? e : tr.GameObject?.Components.Get<Marathon.Game.MarathonEnemy>( FindMode.EnabledInSelf | FindMode.InAncestors );
		if ( by.IsValid() ) ((Component.IDamageable)by).OnDamage( hit );
		return $"{kind} {what}: hit {(blast ? "blast " + hit.IsExplosion : string.Join( ",", tr.Hitbox?.Tags?.TryGetAll() ?? [] ))} at {e.WorldTransform.PointToLocal( tr.HitPosition ):0} barrier {b:0}>{e.Barrier:0} shield {s:0}>{e.Shield:0} health {h:0}>{e.Health:0} act {e.Body.Action:X}";
	}
	Vector3 W( float x, float y, float z ) => e.WorldTransform.PointToWorld( new Vector3( x, y, z ) );
	Vector3 Held( Vector3 rest ) { var bone = e.Body.BoneWorld( 3 ); return bone.PointToWorld( new Rotation( 0.5f, 0.5f, 0.5f, 0.5f ).Inverse * (rest - new Vector3( 0.8612f, 0.0015f, 0.9382f ) * 39.37f) ); }
	await Fresh(); Picture( 0 ); Picture( 35 ); Picture( 90 ); Picture( 180 );
	var weak = Held( weakAt ); var front = e.WorldRotation.Forward * 200;
	o.Add( Shoot( "sheet", W( 230, 10, 60 ), Held( weakAt + new Vector3( 0, 18, 15 ) ), 20 ) );
	o.Add( Shoot( "weak point", weak + front, weak, 20 ) );
	o.Add( Shoot( "just beside it", weak + front + e.WorldRotation.Right * -7, weak + e.WorldRotation.Right * -7, 20 ) );
	o.Add( Shoot( "side", W( 0, 200, 50 ), W( 0, 0, 50 ), 20 ) );
	await Fresh(); o.Add( Shoot( "behind", W( -200, 0, 50 ), W( 0, 0, 50 ), 20 ) );
	await Fresh(); o.Add( Shoot( "blast in front", W( 90, 0, 20 ), W( 0, 0, 50 ), 50, true ) ); o.Add( Shoot( "blast behind", W( -60, 0, 20 ), W( 0, 0, 50 ), 50, true ) );
	await Fresh(); int n = 0; bool red = false; float before = e.Health;
	while ( e.Barrier > 0 && n < 60 ) { weak = Held( weakAt ); Shoot( "", weak + e.WorldRotation.Forward * 200, weak, 20 ); n++; if ( !red && e.Barrier > 0 && n == 2 ) { red = true; Picture( 20 ); } await GameTask.DelayRealtimeSeconds( 0.08f ); }
	o.Add( $"{kind} broke after {n} hits of 20 on the weak point, health {before:0}>{e.Health:0}, act {e.Body.Action:X}" ); Picture( 20 );
	await GameTask.DelayRealtimeSeconds( 0.8f ); Picture( 20 ); o.Add( Shoot( "sheet's place after", W( 200, 0, 50 ), W( 0, 0, 50 ), 20 ) );
	await Fresh(); ((Component.IDamageable)e).OnDamage( new DamageInfo { Damage = 99999, Attacker = player, Weapon = player, Position = e.WorldPosition, Origin = player.WorldPosition } ); await GameTask.DelayRealtimeSeconds( 0.9f ); if ( e.IsValid() ) Picture( 20 ); o.Add( $"{kind} killed outright: {(e.IsValid() ? $"barrier {e.Barrier:0} shown {e.Body.Shielded}" : "gone")}, pictures up to {shot - 1}" );
	if ( e.IsValid() ) e.GameObject.Destroy();
}
cg.Destroy(); floor.Destroy(); return string.Join( "\n", o );
