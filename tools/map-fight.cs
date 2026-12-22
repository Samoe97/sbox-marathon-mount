// Puts enemies on the ground round the player on the open map and logs what they do for 20 seconds. out/map-fight.txt: x y z (metres), then the kinds.
const float M = 39.37f; var dir = "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/"; var scene = Game.ActiveScene; var a = System.IO.File.ReadAllText( dir + "map-fight.txt" ).Trim().Split( ' ' ); var o = new List<string>();
foreach ( var e in scene.GetAllComponents<Marathon.Game.MarathonEnemy>().ToArray() ) e.GameObject.Destroy();
var player = scene.GetAllComponents<PlayerController>().First().GameObject; var at = new Vector3( a[0].ToFloat(), a[1].ToFloat(), a[2].ToFloat() + 0.3f ) * M; player.WorldPosition = at; player.Transform.ClearInterpolation();
var nav = scene.NavMesh; o.Add( $"nav enabled {nav.IsEnabled} generating {nav.IsGenerating} here {nav.GetClosestPoint( at, 200 )}" ); await Task.Delay( 3000 );
o.Add( $"after 3 s: generating {nav.IsGenerating} here {nav.GetClosestPoint( at, 200 )} player {player.WorldPosition / M}" );
var down = scene.Trace.Ray( at + Vector3.Up * 40, at + Vector3.Down * 200 ).IgnoreGameObjectHierarchy( player ).Run(); o.Add( $"ground under player hit {down.Hit} {down.GameObject?.Name} surface {down.Surface?.ResourceName}" );
var made = new List<Marathon.Game.MarathonEnemy>(); int i = 0;
foreach ( var k in a.Skip( 3 ) )
{
	var p = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{k}.prefab" ); if ( p is null ) { o.Add( k + " no prefab" ); continue; }
	Vector3? spot = null; for ( int t = 0; t < 12 && spot is null; t++ ) { var w = at + Rotation.FromYaw( i * 70 + t * 30 ).Forward * 9 * M; if ( nav.GetClosestPoint( w, 150 ) is { } n && n.Distance( at ) > 5 * M ) spot = n; else { var g0 = scene.Trace.Ray( w + Vector3.Up * 60, w + Vector3.Down * 150 ).Run(); if ( g0.Hit && !g0.StartedSolid && t > 8 ) spot = g0.EndPosition; } }
	i++; if ( spot is null ) { o.Add( k + " no room" ); continue; }
	made.Add( GameObject.Clone( p, new Transform( spot.Value, Rotation.FromYaw( Random.Shared.Float( 0, 360 ) ) ) ).GetComponent<Marathon.Game.MarathonEnemy>() );
}
var hp = player.Components.GetAll( FindMode.EverythingInSelfAndDescendants ).First( c => c.GetType().Name == "Player" ); var hpp = hp.GetType().GetProperty( "Health" ); var tf = typeof( Marathon.Game.MarathonEnemy ).GetField( "target", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public );
float lost = 0, t1 = Time.Now, next = 0; var last = made.Select( e => e.WorldPosition ).ToArray(); var gone = new float[made.Count]; int frames = 0;
while ( Time.Now - t1 < 20 )
{
	float h = Convert.ToSingle( hpp.GetValue( hp ) ); if ( h < 60 ) { lost += 100 - h; hpp.SetValue( hp, Convert.ChangeType( 100f, hpp.PropertyType ) ); }
	for ( int q = 0; q < made.Count; q++ ) if ( made[q].IsValid() ) { gone[q] += made[q].WorldPosition.Distance( last[q] ); last[q] = made[q].WorldPosition; }
	if ( Time.Now - t1 >= next ) { next += 4; o.Add( $"{Time.Now - t1:0.0} taken {lost + 100 - Convert.ToSingle( hpp.GetValue( hp ) ):0} " + string.Join( " | ", made.Select( ( e, q ) => !e.IsValid() ? "gone" : $"{e.Kind} {e.WorldPosition.Distance( at ) / M:0.0}m z{(e.WorldPosition.z - at.z) / M:0.0} walked {gone[q] / M:0.0} mood {e.Body.Mood} target {((GameObject)tf.GetValue( e )).IsValid()} hp {e.Health:0}+{e.Shield:0}" ) ) ); }
	await Task.Delay( 30 ); frames++;
}
return string.Join( "\n", o );
