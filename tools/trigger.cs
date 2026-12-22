// trigger.cs : holds and taps the trigger of the guns with special firing modes and prints when each shot left, with ammo, charge and view kick
var scene = Game.ActiveScene; var mnt = Sandbox.Mounting.Directory.Get( "marathon" ); var o = new List<string>(); scene.TimeScale = 1;
var inv = scene.GetAllComponents<BaseInventoryComponent>().First(); bool fire = false, aim = false; Marathon.MarathonWeapon w = null; int last = 0; float t0 = 0, kick = 0; var log = new List<string>();
Action feed = () => { if ( fire ) Input.SetAction( "attack1", true ); if ( aim ) Input.SetAction( "attack2", true ); };
Action watch = () => { if ( w is null || !w.IsValid() ) return; if ( w.Clip1 < last ) log.Add( $"{Time.Now - t0:0.00}{(last - w.Clip1 > 1 ? $"(-{last - w.Clip1})" : "")}" ); last = w.Clip1; if ( w.Owner.IsValid() ) kick = Math.Min( kick, w.Owner.EyeAngles.pitch ); };
using var h1 = scene.AddHook( GameObjectSystem.Stage.StartUpdate, -10000, feed, "mt", "in" ); using var h3 = scene.AddHook( GameObjectSystem.Stage.StartFixedUpdate, -10000, feed, "mt", "inf" ); using var h2 = scene.AddHook( GameObjectSystem.Stage.FinishUpdate, 10000, watch, "mt", "out" );
var guns = System.IO.File.ReadAllLines( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/guns.txt" ).Select( l => l.Trim().Split( '|' ) );
foreach ( var name in new[] { "V75 Scar", "V22 Volt Thrower", "Conquest LMG", "V11 Punch", "V66 Lookout", "V85 Circuit Breaker", "V00 Zeus RG", "V99 Channel Rifle", "D54 Battle Pistol", "BRRT SMG", "M77 Assault Rifle" } )
{
	var a = guns.First( g => g[0] == name ); w = null; foreach ( var i in inv.Items.ToArray() ) i.GameObject.Destroy(); await Task.Delay( 60 );
	inv.Pickup( SceneUtility.GetPrefabScene( await mnt.GetAll( Sandbox.Mounting.ResourceType.PrefabFile ).First( p => p.Path.EndsWith( a[1] + ".prefab" ) ).GetOrCreate() as PrefabFile ) ); await Task.Delay( 100 );
	var x = inv.Items.OfType<Marathon.MarathonWeapon>().First(); if ( !x.IsActive ) inv.Switch( x, true ); await Task.Delay( 1300 ); last = x.Clip1; w = x;
	async Task Go( string label, int ms, bool scoped = false ) { aim = scoped; if ( scoped ) await Task.Delay( 900 ); log.Clear(); w.Owner.EyeAngles = new Angles( 0, 0, 0 ); kick = 0; t0 = Time.Now; fire = true; await Task.Delay( ms ); fire = false; await Task.Delay( 350 ); o.Add( $"{name} {label}: {string.Join( " ", log.Take( 24 ) )} | clip {w.Clip1}/{w.ClipMaxSize} kick {-kick:0.0} end {w.Owner.EyeAngles.pitch:0.0},{w.Owner.EyeAngles.yaw:0.0}" ); aim = false; }
	if ( name.StartsWith( "V75" ) || name.StartsWith( "V22" ) || name.StartsWith( "Conq" ) ) await Go( "hold 2 s", 2000 );
	else if ( name.StartsWith( "V99" ) ) { await Go( "hip tap", 60 ); await Task.Delay( 900 ); await Go( "scoped", 60, true ); }
	else if ( name[0] == 'V' ) { await Go( "tap", 60 ); await Task.Delay( 400 ); await Go( "hold 1.2 s", 1200 ); await Task.Delay( 700 ); await Go( "hold 1.9 s", 1900 ); }
	else await Go( "hold 1 s", 1000 );
}
return string.Join( "\n", o );
