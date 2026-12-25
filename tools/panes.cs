// panes.cs : whether every pane that breaks on the open map can be hit somewhere, once what is solid around it is there
const float M = 39.37f; var scene = Game.ActiveScene; var o = new List<string>(); var BF = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public; T K<T>( Component p, string n ) { var k = p.GetType().GetField( "Kind", BF ).GetValue( p ); return (T)k.GetType().GetProperty( n, BF ).GetValue( k ); }
int all = 0, whole = 0, partly = 0, never = 0;
foreach ( var p in scene.GetAllComponents<Marathon.Game.MapPane>().Where( p => K<int>( p, "Cracked" ) >= 0 ) )
{
	all++; var b = K<BBox>( p, "Box" ); var d = p.WorldRotation.Forward; int hit = 0, tried = 0;
	for ( float z = 0.1f; z < 1; z += 0.2f ) foreach ( float y in new[] { 0.2f, 0.5f, 0.8f } ) { var m = p.WorldTransform.PointToWorld( b.Mins + b.Size * new Vector3( 0.5f, y, z ) ); foreach ( int side in new[] { 1, -1 } ) { tried++; if ( scene.Trace.Ray( m + d * 60 * side, m ).WithoutTags( "player" ).Run() is { Hit: true } r && r.GameObject == p.GameObject ) hit++; } }
	if ( hit == tried ) whole++; else if ( hit > 0 ) partly++; else { never++; o.Add( $"never: {p.WorldTransform.PointToWorld( b.Center ) / M}" ); }
}
o.Insert( 0, $"{all} panes break: {whole} open all over, {partly} partly behind something, {never} never hit" ); return string.Join( "\n", o );
