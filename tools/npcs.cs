// Puts every enemy in a row, frozen (no thinking), high above the map, for pictures. tools/npcs.sh takes them.
var scene = Game.ActiveScene; foreach ( var g in scene.GetAllObjects( false ).Where( x => x.Name == "npcshot" ).ToArray() ) g.Destroy();
var ids = System.IO.File.ReadAllText( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/npcs.txt" ).Trim().Split( ' ' ); var o = new List<string>();
for ( int i = 0; i < ids.Length; i++ )
{
	var prefab = await ResourceLibrary.LoadAsync<PrefabFile>( $"mount://marathon/enemies/{ids[i]}.prefab" ); if ( prefab is null ) { o.Add( $"{ids[i]} no prefab" ); continue; }
	var root = GameObject.Clone( prefab, new CloneConfig { StartEnabled = false } );
	var body = root.Children.First( x => x.Name == "body" ); var scale = body.LocalScale; body.SetParent( null ); body.LocalScale = scale; body.Name = "npcshot"; root.Destroy();
	body.WorldPosition = new Vector3( 0, (i - (ids.Length - 1) / 2f) * -(ids.Length > 0 && ids.Contains( "tick_queen" ) ? 170 : 75), 3000 ); body.WorldRotation = Rotation.FromYaw( 180 ); body.Enabled = true;
	var a = body.Components.Get<Marathon.Game.EnemyAnimator>(); await GameTask.DelaySeconds( 0.1f );
	o.Add( $"{ids[i]} ready {a.Ready} walk {a.WalkSpeed:0} run {a.RunSpeed:0} sprint {a.SprintSpeed:0} gun {a.Gun is not null}" );
}
return string.Join( "\n", o );
