// does Reload() start on an empty gun, straight after a finished partial reload? (guns.txt lines, or film.txt if present in out/only.txt)
var dir = "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/"; var scene = Game.ActiveScene; var mnt = Sandbox.Mounting.Directory.Get( "marathon" ); var o = new List<string>();
var inv = scene.GetAllComponents<BaseInventoryComponent>().First();
foreach ( var line in System.IO.File.ReadAllLines( dir + "out/only.txt" ) )
{
	var a = line.Trim().Split( '|' ); if ( a.Length < 2 ) continue;
	foreach ( var i in inv.Items.ToArray() ) i.GameObject.Destroy(); await Task.Delay( 60 );
	var loader = mnt.GetAll( Sandbox.Mounting.ResourceType.PrefabFile ).First( p => p.Path.EndsWith( a[1] + ".prefab" ) );
	inv.Pickup( SceneUtility.GetPrefabScene( await loader.GetOrCreate() as PrefabFile ) ); await Task.Delay( 100 );
	var w = inv.Items.OfType<Marathon.MarathonWeapon>().First(); if ( !w.IsActive ) inv.Switch( w, true ); await Task.Delay( 1100 );
	var s = $"{a[0]}:"; string St() => $"clip {w.Clip1}/{w.ClipMaxSize} can {w.CanReload()} rel {w.IsReloading} time {w.ReloadTime:0.00} {w.AnimStatus}";
	w.Clip1 = Math.Min( 3, w.ClipMaxSize - 1 ); await Task.Delay( 60 ); s += "\n  before " + St(); w.Reload(); await Task.Delay( 150 ); s += "\n  partial " + St();
	for ( int q = 0; q < 500 && w.IsReloading; q++ ) await Task.Delay( 20 ); await Task.Delay( 700 ); s += "\n  done " + St();
	w.Clip1 = 0; await Task.Delay( 120 ); s += "\n  emptied " + St(); w.Reload(); await Task.Delay( 200 ); s += "\n  after " + St(); o.Add( s );
}
return string.Join( "\n", o );
