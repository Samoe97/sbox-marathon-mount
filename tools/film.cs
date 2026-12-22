// film.txt lines: name|hash|jump/reload/empty/fire|frames|step ms   -> film/<n>_<k>.png
var dir = "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/";
var scene = Game.ActiveScene; var mnt = Sandbox.Mounting.Directory.Get( "marathon" ); var o = new List<string>();
System.IO.Directory.CreateDirectory( dir + "film" );
var inv = scene.GetAllComponents<BaseInventoryComponent>().First(); var bmp = new Bitmap( 640, 360 );
foreach ( var line in System.IO.File.ReadAllLines( dir + "film.txt" ) )
{
	var a = line.Trim().Split( '|' ); if ( a.Length < 5 ) continue; int n = a[3].ToInt(), step = a[4].ToInt(); scene.TimeScale = 1;
	var w = inv.Items.OfType<Marathon.MarathonWeapon>().FirstOrDefault( x => x.WeaponName == a[0] );
	if ( w is null )
	{
		foreach ( var i in inv.Items.ToArray() ) i.GameObject.Destroy(); await Task.Delay( 60 );
		var loader = mnt.GetAll( Sandbox.Mounting.ResourceType.PrefabFile ).First( p => p.Path.EndsWith( a[1] + ".prefab" ) );
		inv.Pickup( SceneUtility.GetPrefabScene( await loader.GetOrCreate() as PrefabFile ) ); await Task.Delay( 100 );
		w = inv.Items.OfType<Marathon.MarathonWeapon>().First(); if ( !w.IsActive ) inv.Switch( w, true ); await Task.Delay( 1100 );
	}
	else { for ( int q = 0; q < 500 && w.IsReloading; q++ ) await Task.Delay( 20 ); await Task.Delay( 700 ); }
	for ( int q = 0; q < 200 && w.AnimStatus.StartsWith( "Ready" ); q++ ) await Task.Delay( 20 );
	if ( step == 0 ) step = Math.Max( 60, (int)(w.ReloadTime * 1000 / n) ); float t0 = 0; int k = 0; bool on = false; var st = new List<string>();
	bool press = false;
	Action feed = () => { if ( press ) Input.SetAction( "jump", true ); };
	Action snap = () => { if ( !on || k >= n || (Time.Now - t0) * 1000 < k * step ) return; scene.Camera.RenderToBitmap( bmp ); System.IO.File.WriteAllBytes( $"{dir}film/{k:00}_{a[0].Replace( ' ', '_' )}_{a[2]}.png", bmp.ToPng() ); st.Add( w.AnimStatus ); k++; };
	using var h1 = scene.AddHook( GameObjectSystem.Stage.StartUpdate, -10000, feed, "mt", "in" ); using var h3 = scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -10000, feed, "mt", "inf" ); using var h2 = scene.AddHook( GameObjectSystem.Stage.FinishUpdate, 10000, snap, "mt", "out" );
	if ( a[2] == "reload" ) { w.Clip1 = Math.Min( 3, w.ClipMaxSize - 1 ); await Task.Delay( 60 ); }
	if ( a[2] == "empty" ) { w.Clip1 = 0; await Task.Delay( 120 ); }
	scene.TimeScale = a[4] == "0" ? 1f : 0.5f; t0 = Time.Now; on = true;
	if ( a[2] == "jump" ) { press = true; for ( int q = 0; q < 200 && w.Owner.IsOnGround; q++ ) await Task.Delay( 10 ); press = false; } else if ( a[2] == "fire" ) w.FirePrimary(); else w.Reload();
	var limit = DateTime.UtcNow.AddSeconds( 2 + n * step / 500.0 * 1.5 ); while ( k < n && DateTime.UtcNow < limit ) await Task.Delay( 10 );
	on = false; scene.TimeScale = 1; o.Add( $"{a[0]} {a[2]} {k}: " + string.Join( ", ", st ) );
}
return string.Join( "\n", o );
