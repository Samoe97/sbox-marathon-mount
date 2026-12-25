using Marathon.Formats;
using Marathon.Game;

namespace Marathon;

/// <summary>
/// Dire Marsh's anomaly: a see-through layer that bends what is behind it, and a wall behind that. The game draws both with shaders of
/// their own, which move all the time, so they can't be baked: marathon_rift.shader and marathon_rift_wall.shader do the same with the
/// materials' own numbers.
/// </summary>
internal static class RiftSurface
{
	/// <summary>Registers in the shader's table of numbers.</summary>
	const int Registers = 103;

	/// <summary>The shaders that work this way, one for each map the anomaly is on.</summary>
	static readonly uint[] _shaders = [0x80B4CDCE];

	public static bool Is( MarathonMount mount, uint hash ) => mount.ReadTag( hash ) is { Length: > 0x2E8 } d && _shaders.Contains( TigerArray.U32( d, 0x278 ) );

	/// <summary>The shaders of the wall behind the curtains, by where each keeps the numbers.</summary>
	static readonly Dictionary<uint, int[]> _walls = new()
	{
		[0x80B4CDB6] = [6, 9, 12, 7, 15, 18, 19, 20, 29, 35, 38, 39, 42, 47, 48, 49, 50, 51, 26, 52, 55, 56, 28, 43, 46, 58, 59, 65, 72],
		[0x80B4CDB1] = [24, 26, 29, 25, 32, 35, 36, 37, 44, 50, 53, 54, 57, 62, 8, 9, 12, 63, 10, 14, 66, 67, 15, 58, 61, 69, 70, 76, 83],
	};

	/// <summary>Of <see cref="_walls"/>, the one that ends in the open.</summary>
	const uint Ending = 0x80B4CDB1;

	public static bool IsWall( MarathonMount mount, uint hash ) => mount.ReadTag( hash ) is { Length: > 0x2E8 } d && _walls.ContainsKey( TigerArray.U32( d, 0x278 ) );

	/// <summary>A material's numbers, and what they are given to.</summary>
	sealed class Table
	{
		/// <summary>Seconds between the two moments its movements are measured at.</summary>
		const float Soon = 0.01f;
		readonly MarathonMount _mount;
		readonly float[] _now, _then;
		readonly uint[] _textures;
		public readonly Material Material;
		public readonly int Registers;

		public Table( MarathonMount mount, uint hash, string shader )
		{
			_mount = mount;
			var data = mount.ReadTag( hash );
			(_now, _then) = (new DxilMaterial( data, null, mount.ReadTagData ).Constants, new DxilMaterial( data, null, mount.ReadTagData, Soon ).Constants);
			Registers = _now.Length / 4;
			_textures = GearModelLoader.MaterialTextures( mount, hash );
			Material = Material.Create( $"{shader}_{hash:x8}", $"shaders/{shader}.shader" );
		}

		public float N( int register, int channel = 0 ) => _now[register * 4 + channel];
		public Vector4 All( int register ) => new( N( register ), N( register, 1 ), N( register, 2 ), N( register, 3 ) );
		public Vector3 Three( int register ) => new( N( register ), N( register, 1 ), N( register, 2 ) );
		public Vector2 Two( int register ) => new( N( register ), N( register, 1 ) );
		/// <summary>The offset, the factor, and the least and the most, each in a register of its own.</summary>
		public Vector4 Fit( int numbers, int least, int most ) => new( N( numbers, 1 ), N( numbers ), N( least ), N( most ) );

		/// <summary>A texture's number is kept as the bits of its register.</summary>
		public void Picture( string name, int register )
		{
			int slot = BitConverter.SingleToInt32Bits( N( register ) );
			if ( slot >= 0 && slot < _textures.Length && _textures[slot] is not (0 or 0xFFFFFFFF) and var texture ) Material.Set( name, _mount.LoadTexture( texture ) );
		}

		public void Air( MapSky sky, float share )
		{
			static Vector3 Of( Color c ) => new( c.r, c.g, c.b );
			Material.Set( "HazeHigh", Of( sky.Zenith ) );
			Material.Set( "HazeLow", Of( sky.Horizon ) );
			Material.Set( "HazeGlow", Of( sky.Glow ) );
			Material.Set( "Haze", share );
		}

		public void Place( string name, int register )
		{
			Material.Set( name + "At", All( register ) );
			float Speed( int channel )
			{
				float moved = _then[register * 4 + channel] - _now[register * 4 + channel];
				return (moved - MathF.Round( moved )) / Soon;
			}
			Material.Set( name + "Speed", new Vector2( Speed( 2 ), Speed( 3 ) ) );
		}
	}

	/// <summary>How much of the wall and of the curtain the air before them hides. The mount's own: the game's air is far thicker there than s&box's fog.</summary>
	const float WallHaze = 0.8f, CurtainHaze = 0.5f;

	/// <summary>The wall. Only on the main thread.</summary>
	public static Material Wall( MarathonMount mount, uint hash, MapLook look )
	{
		uint shader = TigerArray.U32( mount.ReadTag( hash ), 0x278 );
		var t = new Table( mount, hash, "marathon_rift_wall" );
		var at = _walls[shader];
		var material = t.Material;
		t.Picture( "Depth", at[3] );
		t.Picture( "Spots", at[4] );
		t.Picture( "Ripples", at[18] );
		t.Picture( "Wear", at[22] );
		t.Place( "Depth", at[0] );
		t.Place( "Wear", at[19] );
		material.Set( "DepthMetres", t.N( at[2] ) );
		material.Set( "Corner", 0.05f );
		material.Set( "SpotsFit", t.Fit( at[5], at[5] - 2, at[5] - 1 ) );
		material.Set( "LightPlain", t.Three( at[6] ) );
		material.Set( "LightSpots", t.Three( at[7] ) );
		material.Set( "Light", t.Three( at[8] ) );
		material.Set( "LowHeight", new Vector2( t.N( at[9] ), t.N( at[11] ) ) );
		material.Set( "LowFit", t.Fit( at[10], at[10] - 2, at[10] - 1 ) );
		material.Set( "GroundFit", t.Fit( at[12], at[12] - 2, at[12] - 1 ) );
		material.Set( "Stir", new Vector4( t.N( at[13] ), t.N( at[13], 1 ), t.N( at[16] ) / 3, t.N( at[17] ) ) );
		material.Set( "TurnX", t.All( at[14] ) );
		material.Set( "TurnY", t.All( at[15] ) );
		material.Set( "WearFit", t.Fit( at[20], at[20] - 2, at[20] - 1 ) );
		material.Set( "WearShare", t.N( at[21] ) );
		material.Set( "AlongFit", t.Fit( at[24], at[24] - 2, at[24] - 1 ) );
		material.Set( "Worn", t.Three( at[25] ) );
		material.Set( "Whole", t.Three( at[26] ) );
		material.Set( "Strength", t.N( at[27] ) );
		material.Set( "Base", t.Three( 3 ) );
		material.Set( "Glitter", t.N( at[28] ) );
		t.Air( look.Sky, WallHaze );
		if ( shader != Ending ) return material;
		material.SetFeature( "F_CUTOUT", 1 );
		material.Set( "Edge", new Vector4( t.N( 6, 1 ), t.N( 6 ), t.N( 19 ), 0 ) );
		material.Set( "EdgeStir", new Vector4( t.N( 7 ), t.N( 7, 1 ), t.N( 12 ) / 4, 0 ) );
		return material;
	}

	/// <summary>How high the ground is, in squares; for the wall, which is brighter near it.</summary>
	public sealed class GroundHeights
	{
		/// <summary>Metres to a side.</summary>
		const int Square = 2;
		readonly Dictionary<(int, int), float> _heights = new();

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
				}
			}
			return made;
		}

		static (int, int) Of( Vector3 at ) => ((int)MathF.Floor( at.x / Square ), (int)MathF.Floor( at.y / Square ));

		/// <summary>How far above the ground a place is, or below it, in metres.</summary>
		public float Above( Vector3 at )
		{
			const int Far = 8;
			var (x, y) = Of( at );
			for ( int ring = 0; ring <= Far; ring++ )
				for ( int i = -ring; i <= ring; i++ )
					for ( int j = -ring; j <= ring; j += Math.Abs( i ) == ring ? 1 : Math.Max( 1, ring * 2 ) )
						if ( _heights.TryGetValue( (x + i, y + j), out float height ) ) return MathF.Abs( at.z - height );
			return float.MaxValue;
		}
	}

	/// <summary>The see-through layer. Only on the main thread.</summary>
	public static Material Build( MarathonMount mount, uint hash, MapLook look )
	{
		var t = new Table( mount, hash, "marathon_rift" );
		if ( t.Registers != Registers ) return null;
		var material = t.Material;
		material.SetFeature( "F_BLENDED", 1 );
		t.Picture( "Streaks", 29 );
		t.Picture( "Wear", 35 );
		t.Picture( "Push", 40 );
		t.Picture( "Colors", 47 );
		t.Picture( "Ripples", 59 );
		t.Picture( "Mist", 70 );
		t.Place( "Streaks", 28 );
		t.Place( "StreaksWear", 34 );
		t.Place( "Push", 39 );
		t.Place( "Near", 45 );
		t.Place( "Far", 49 );
		t.Place( "MistRipples", 58 );
		t.Place( "Mist", 69 );
		t.Place( "Behind", 76 );
		t.Place( "Wear", 85 );
		t.Place( "Ripples", 90 );
		material.Set( "StreaksFit", t.Fit( 33, 31, 32 ) );
		material.Set( "StreaksColor", t.Three( 37 ) );
		material.Set( "StreaksShare", new Vector2( t.N( 36 ), t.N( 27 ) ) );
		material.Set( "StreaksRange", t.Two( 26 ) );
		material.Set( "Sharpness", t.N( 38 ) );
		material.Set( "PushFit", new Vector3( t.N( 42 ), t.N( 42, 1 ), t.N( 41 ) ) );
		material.Set( "Depths", new Vector2( t.N( 43 ), t.N( 48 ) ) );
		material.Set( "FarPower", t.N( 50 ) );
		material.Set( "HueSaturationValue", new Vector3( t.N( 51 ), t.N( 52 ), t.N( 53 ) ) );
		material.Set( "Contrast", t.Two( 56 ) );
		material.Set( "MistFit", t.Fit( 73, 71, 72 ) );
		material.Set( "MistColor", t.Three( 57 ) );
		material.Set( "MistShare", t.N( 62 ) );
		material.Set( "MistRipples", new Vector2( t.N( 61 ), 0 ) * t.N( 62 ) * 4.595f );
		material.Set( "RipplesFit", t.Two( 91 ) );
		material.Set( "Least", t.Three( 74 ) );
		material.Set( "Light", t.Three( 75 ) * t.N( 81 ) * look.Rift );
		material.Set( "Bend", new Vector4( t.N( 77 ), t.N( 36 ), t.N( 78 ), t.N( 78, 1 ) ) );
		material.Set( "BendMiddle", t.Two( 79 ) );
		material.Set( "Bright", (t.Three( 93 ) + t.Three( 94 ) * (1 - t.N( 20 ))) * t.N( 101 ) );
		material.Set( "FadeFit", t.Fit( 84, 82, 83 ) );
		material.Set( "WearFit", t.Fit( 88, 86, 87 ) );
		material.Set( "WearShare", t.N( 89 ) );
		t.Air( look.Sky, CurtainHaze );
		return material;
	}
}

/// <summary>
/// A point of the anomaly. How far it has faded, 0 to 1, is an angle of up to a right one that the tangent is turned by, and how
/// far above the ground it is is how much longer than usual the normal is, in steps of 15 metres.
/// </summary>
public struct RiftVertex( Vector3 position, Vector3 normal, Vector2 texcoord, float fade, float height = 0 ) : IMapVertex
{
	readonly Vector3 IMapVertex.At => Position;

	[VertexLayout.Position]
	public Vector3 Position = position;

	[VertexLayout.Normal]
	public Vector3 Normal = normal * (1 + MathF.Min( height, 60 ) / 15);

	[VertexLayout.Tangent]
	public Vector4 Tangent = new( MathF.Cos( fade * MathF.PI / 2 ), MathF.Sin( fade * MathF.PI / 2 ), 0, 1 );

	[VertexLayout.TexCoord]
	public Vector2 TexCoord = texcoord;
}
