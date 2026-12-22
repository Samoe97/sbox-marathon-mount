// Whether a turret notices the player from every way it can be placed: on the floor facing eight ways, under a ceiling, and put on the ceiling itself.
var scene = Game.ActiveScene; var at = new Vector3( 0, 0, 6000 ); var o = new List<string>(); var FF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var tf = typeof( Marathon.Game.MarathonEnemy ).GetField( "target", FF );
foreach ( var e in scene.GetAllComponents<Marathon.Game.MarathonEnemy>().ToArray() ) e.GameObject.Destroy(); foreach ( var x in scene.GetAllObjects( true ).Where( x => x.Name is "arena" or "ceiling" ).ToArray() ) x.Destroy();
void Box( string n, Vector3 p, Vector3 s ) { var g = new GameObject( true, n ); g.WorldPosition = at + p; var c = g.AddComponent<BoxCollider>(); c.Scale = s; c.Static = true; }
Box( "arena", new Vector3( 0, 0, -20 ), new Vector3( 3000, 3000, 40 ) );
var player = scene.GetAllComponents<BaseInventoryComponent>().First().GameObject.Root; var hp = player.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).First( c => c.GetType().Name == "Player" ); var hpp = hp.GetType().GetProperty( "Health" );
var p = await ResourceLibrary.LoadAsync<PrefabFile>( "mount://marathon/enemies/turret.prefab" );
async Task Try( string name, Vector3 where, Rotation facing )
{
	player.WorldPosition = at + Vector3.Up * 5; player.Transform.ClearInterpolation(); hpp.SetValue( hp, Convert.ChangeType( 100f, hpp.PropertyType ) );
	var t = GameObject.Clone( p, new Transform( at + where, facing ) ).GetComponent<Marathon.Game.MarathonEnemy>(); float t0 = Time.Now, saw = -1, hit = -1;
	while ( Time.Now - t0 < 3.5f && hit < 0 ) { if ( saw < 0 && ((GameObject)tf.GetValue( t )).IsValid() ) saw = Time.Now - t0; if ( Convert.ToSingle( hpp.GetValue( hp ) ) < 99 ) hit = Time.Now - t0; await Task.Delay( 30 ); }
	o.Add( $"{name}: noticed {saw:0.0} s, hit {hit:0.0} s, eye {t.EyeHeight:0}, body {t.Body.LocalPosition.z:0}{(hit < 0 ? $", player valid {player.IsValid()} active {player.Active} health {hpp.GetValue( hp )} at {player.WorldPosition - at}, turret at {t.WorldPosition - at}, players {scene.GetAllComponents<BaseInventoryComponent>().Count()}" : "")}" ); t.GameObject.Destroy(); await Task.Delay( 100 );
}
foreach ( var yaw in new[] { 0, 90, 135, 180 } ) await Try( $"floor, turned {yaw} from the player", new Vector3( 400, 0, 0 ), Rotation.FromYaw( 180 + yaw ) );
Box( "ceiling", new Vector3( 400, 0, 207 ), new Vector3( 300, 300, 20 ) ); await Task.Delay( 200 );
await Try( "under a ceiling, turned away", new Vector3( 400, 0, 0 ), Rotation.Identity );
await Try( "put on the ceiling, facing", new Vector3( 400, 0, 197 ), Rotation.FromYaw( 180 ) );
await Try( "put on the ceiling, upside down", new Vector3( 400, 0, 197 ), Rotation.From( 0, 180, 180 ) );
hpp.SetValue( hp, Convert.ChangeType( 100f, hpp.PropertyType ) ); return string.Join( "\n", o );
