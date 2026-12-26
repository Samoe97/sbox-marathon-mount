using Marathon.Formats;

namespace Marathon.Game;

/// <summary>
/// Banks of mist that lie in a map's hollows, out in the open. The game's own aren't in its files, so where they lie and how
/// thick they are is the mount's choice.
/// </summary>
internal sealed class MapMist
{
	const float Metre = MapModels.Metre;
	/// <summary>How far apart banks are, and how wide and high one is, in metres. It thins out from its middle to its edges.</summary>
	const float Apart = 40, Wide = 84, High = 13;
	/// <summary>How far around a place its ground is compared with, in metres.</summary>
	const float Around = 45;
	/// <summary>The engine draws mist up to 4096 units away.</summary>
	const float Seen = 104;

	readonly List<(Vector3 At, float Strength)> _banks = new();
	readonly List<SceneFogVolume> _volumes = new();
	RealTimeUntil _next;

	/// <summary>Finds the hollows. For a worker thread.</summary>
	/// <param name="indoors">Rooms without a sky, in metres.</param>
	/// <param name="strength">See <see cref="MapLook.Mist"/>.</param>
	public static MapMist Settle( GroundHeights heights, IReadOnlyList<RoomLight.Room> indoors, float strength )
	{
		var mist = new MapMist();
		var random = new System.Random( 7 );
		for ( float x = heights.Mins.x; x < heights.Maxs.x; x += Apart )
			for ( float y = heights.Mins.y; y < heights.Maxs.y; y += Apart )
			{
				var at = new Vector2( x + random.Float( -0.3f, 0.3f ) * Apart, y + random.Float( -0.3f, 0.3f ) * Apart );
				float patchy = random.Float( 0.45f, 1 );
				if ( heights.At( at ) is not { } ground ) continue;
				float sum = 0;
				int count = 0;
				for ( int i = 0; i < 8; i++ )
					if ( heights.At( at + new Vector2( MathF.Cos( i * MathF.PI / 4 ), MathF.Sin( i * MathF.PI / 4 ) ) * Around ) is { } other ) (sum, count) = (sum + other, count + 1);
				// Level ground has some, a hollow of 3 m all of it, and a rise of 2 m none.
				float low = count == 0 ? 0 : Math.Clamp( (sum / count - ground + 2) / 5, 0, 1 );
				var middle = new Vector3( at.x, at.y, ground + 2 );
				if ( low * patchy < 0.15f || indoors.Any( r => r.Box.Grow( 1 ).Contains( r.Rotation.Inverse * (middle - r.Taken) ) ) ) continue;
				mist._banks.Add( (middle * Metre, strength * low * patchy) );
			}
		return mist;
	}

	/// <summary>Moves the mist to the banks nearest the viewer.</summary>
	public void Update( SceneWorld world, Vector3 eye, Color color, int most )
	{
		if ( !_next ) return;
		_next = 0.5f;
		float reach = (Seen + Wide / 2) * Metre;
		var near = _banks.Where( b => b.At.Distance( eye ) < reach ).OrderBy( b => b.At.Distance( eye ) ).Take( most ).ToArray();
		while ( _volumes.Count < most ) _volumes.Add( new SceneFogVolume( world, Transform.Zero, BBox.FromPositionAndSize( 0, new Vector3( Wide, Wide, High ) * Metre ), 0, 1 ) { Color = color } );
		for ( int i = 0; i < _volumes.Count; i++ )
		{
			// One that isn't needed stays, without strength: far below, where it covers nothing.
			var (at, strength) = i < near.Length ? near[i] : (Vector3.Down * 5000 * Metre, 0);
			if ( _volumes[i].Transform.Position == at ) continue;
			_volumes[i].Transform = new Transform( at );
			_volumes[i].FogStrength = strength;
		}
	}

	public void Delete()
	{
		foreach ( var volume in _volumes ) volume.Delete();
		_volumes.Clear();
	}
}

/// <summary>How high a map's ground is, in metres.</summary>
internal sealed class GroundHeights
{
	/// <summary>Metres to a side.</summary>
	const int Square = 2;
	/// <summary>How many squares away the ground may be to still count.</summary>
	const int Far = 8;
	readonly Dictionary<(int, int), float> _heights = new();
	public Vector2 Mins = float.MaxValue, Maxs = float.MinValue;

	public static GroundHeights Read( MarathonMount mount, IEnumerable<uint> tiles )
	{
		var made = new GroundHeights();
		foreach ( uint tag in tiles )
		{
			var tile = TerrainTile.Read( mount.ReadTag( tag ) );
			if ( mount.ReadTagData( tile.Vertices ) is not { } vertices ) continue;
			for ( int i = 0; i < vertices.Length / 8; i++ )
			{
				var at = tile.Position( vertices, i );
				var square = Of( at );
				made._heights[square] = made._heights.TryGetValue( square, out float known ) ? MathF.Max( known, at.z ) : at.z;
				made.Mins = Vector2.Min( made.Mins, at );
				made.Maxs = Vector2.Max( made.Maxs, at );
			}
		}
		return made;
	}

	static (int, int) Of( Vector2 at ) => ((int)MathF.Floor( at.x / Square ), (int)MathF.Floor( at.y / Square ));

	/// <summary>How high the ground nearest a place is; null if there is none.</summary>
	public float? At( Vector2 at )
	{
		var (x, y) = Of( at );
		for ( int ring = 0; ring <= Far; ring++ )
			for ( int i = -ring; i <= ring; i++ )
				for ( int j = -ring; j <= ring; j += Math.Abs( i ) == ring ? 1 : Math.Max( 1, ring * 2 ) )
					if ( _heights.TryGetValue( (x + i, y + j), out float height ) ) return height;
		return null;
	}

	/// <summary>How far above the ground a place is, or below it, in metres.</summary>
	public float Above( Vector3 at ) => At( at ) is { } height ? MathF.Abs( at.z - height ) : float.MaxValue;
}
