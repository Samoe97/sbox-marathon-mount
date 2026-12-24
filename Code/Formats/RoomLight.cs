namespace Marathon.Formats;

/// <summary>
/// The light inside a map's rooms (class 80807F4B): boxes, each with a picture of its surroundings all round, taken by the
/// game's makers with all lamps lit. What stands in a box takes its ambient light and its reflections from the picture.
/// </summary>
internal static class RoomLight
{
	/// <param name="Taken">Where in the map the picture was taken from.</param>
	/// <param name="Rotation">The box's. The picture's own sides always lie along the map's axes.</param>
	/// <param name="Box">Seen from <paramref name="Taken"/>, along the box's own axes. In metres, as is <paramref name="Taken"/>.</param>
	/// <param name="Picture">A cube texture (<see cref="Picture"/>).</param>
	public readonly record struct Room( Vector3 Taken, Rotation Rotation, BBox Box, float Strength, uint Picture );

	const int First = 0x60, Size = 0x1E0;

	public static IEnumerable<Room> Read( byte[] d )
	{
		int count = d is { Length: >= First } ? Math.Min( BitConverter.ToInt32( d, 0x10 ), (d.Length - First) / Size ) : 0;
		for ( int i = 0; i < count; i++ )
		{
			int at = First + i * Size;
			uint picture = TigerArray.U32( d, at + 0x1B0 );
			float strength = TigerArray.F( d, at + 0x20 );
			if ( picture is 0 or 0xFFFFFFFF || !(strength > 0) ) continue;
			var half = TigerArray.Vector( d, at );
			Vector3 x = TigerArray.Vector( d, at + 0x110 ), y = TigerArray.Vector( d, at + 0x120 ), z = TigerArray.Vector( d, at + 0x130 );
			Vector3 taken = TigerArray.Vector( d, at + 0x10 ), off = TigerArray.Vector( d, at + 0xE0 ) - taken;
			var middle = new Vector3( off.Dot( x ), off.Dot( y ), off.Dot( z ) );
			yield return new Room( taken, Rotation.LookAt( x, z ), new BBox( middle - half, middle + half ), strength, picture );
		}
	}

	/// <summary>Pixels along a side of the pictures' part that is kept with their header: the third of the levels, and all smaller ones.</summary>
	public const int Side = 64;
	/// <summary>Levels in that part.</summary>
	public const int Levels = 7;
	/// <summary>Bytes in that part: 16 for each four by four pixels, six sides to a level.</summary>
	public const int Length = 32928;
	/// <summary>The same for <see cref="Remake"/>'s pictures.</summary>
	public const int TurnedSide = Side / 2, TurnedLevels = Levels - 1;

	/// <summary>How bright a picture is on average, from its smallest level.</summary>
	public static float Brightness( byte[] picture )
	{
		var pixels = new float[48];
		float sum = 0;
		for ( int side = 0; side < 6; side++ )
		{
			Block( picture.AsSpan( Length - (6 - side) * 16, 16 ), pixels );
			sum += MathF.Max( pixels[0], MathF.Max( pixels[1], pixels[2] ) );
		}
		return sum / 6;
	}

	/// <summary>Light from everywhere in the open: the sky, the ground below and a brighter patch by the sun.</summary>
	public readonly record struct Open( Color Above, Color Below, Color Sun, Vector3 ToSun )
	{
		/// <param name="way">A direction.</param>
		/// <param name="wide">How much of the sky around it to take in, 0 to 1.</param>
		public Vector3 At( Vector3 way, float wide )
		{
			var light = Color.Lerp( Below, Above, Math.Clamp( way.z / (0.15f + 1.2f * wide) * 0.5f + 0.5f, 0, 1 ) ) + Sun * MathF.Pow( MathF.Max( 0, way.Dot( ToSun ) ), 4 );
			return new( light.r, light.g, light.b );
		}
	}

	/// <summary>Share of the upper half of a picture that is open sky. The game leaves that black, as it has the sky's light from elsewhere.</summary>
	public static float Sky( byte[] picture )
	{
		var pixels = Level( picture.AsSpan( LevelStart( 2 ), 6 * 16 * 16 ), Side >> 2 );
		int black = 0, all = 0, side = Side >> 2;
		for ( int face = 0; face < 6; face++ )
			for ( int y = 0; y < side; y++ )
				for ( int x = 0; x < side; x++ )
				{
					if ( Way( face, (x + 0.5f) / side * 2 - 1, (y + 0.5f) / side * 2 - 1 ).z <= 0 ) continue;
					all++;
					if ( IsBlack( Pixel( pixels, side, face, x, y ) ) ) black++;
				}
		return (float)black / all;
	}

	static bool IsBlack( Vector3 light ) => light.x + light.y + light.z < 1e-4f;

	static int LevelStart( int level )
	{
		int at = 0;
		for ( int i = 0; i < level; i++ ) at += 6 * 16 * Math.Max( 1, (Side >> i) / 4 ) * Math.Max( 1, (Side >> i) / 4 );
		return at;
	}

	/// <summary>
	/// The picture with its sides along a turned box's axes, where the engine looks for them, and with the sky filled in;
	/// half as large, as 16-bit floats, four to a pixel.
	/// </summary>
	/// <param name="open">What the sky and, below the horizon, whatever else is missing give off; null to leave it black.</param>
	public static byte[] Remake( byte[] picture, Rotation turn, Open? open )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		float[] sharpest = null;
		for ( int level = 1; level < Levels; level++ )
		{
			int side = Side >> level, blocks = Math.Max( 1, side / 4 );
			// With the sky filled in, the game's own smaller levels are of no use: the black is mixed into them.
			if ( level == 1 || open is null ) sharpest = Level( picture.AsSpan( LevelStart( level ), 6 * 16 * blocks * blocks ), side );
			int from = open is null ? side : Side >> 1;
			// Small levels are few pixels each: several looks into each keep the turn exact.
			int looks = open is null ? side > 8 ? 2 : 4 : Math.Max( 2, from / side );
			Write( writer, side, looks, way =>
			{
				way = turn * way;
				var light = Look( sharpest, from, way );
				return open is { } sky && IsBlack( light ) ? sky.At( way.Normal, 0.3f ) : light;
			} );
		}
		return stream.ToArray();
	}

	/// <summary>What <see cref="Remake"/> would give for a place with nothing around it.</summary>
	public static byte[] Make( Open open )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		// The smallest level, one pixel a side, lights what isn't shiny: with light from half of all directions.
		for ( int side = TurnedSide; side > 0; side /= 2 )
		{
			int looks = Math.Max( 1, 8 / side );
			Write( writer, side, looks, way => open.At( way.Normal, 1 - 1f / looks ) );
		}
		return stream.ToArray();
	}

	/// <summary>One level of a cube texture, each pixel the average of several looks.</summary>
	static void Write( BinaryWriter writer, int side, int looks, Func<Vector3, Vector3> light )
	{
		for ( int face = 0; face < 6; face++ )
			for ( int py = 0; py < side; py++ )
				for ( int px = 0; px < side; px++ )
				{
					var sum = Vector3.Zero;
					for ( int s = 0; s < looks * looks; s++ )
						sum += light( Way( face, (px + (s % looks + 0.5f) / looks) / side * 2 - 1, (py + (s / looks + 0.5f) / looks) / side * 2 - 1 ) );
					sum /= looks * looks;
					writer.Write( (Half)sum.x );
					writer.Write( (Half)sum.y );
					writer.Write( (Half)sum.z );
					writer.Write( (Half)1f );
				}
	}

	/// <summary>The direction of a point on one of a cube texture's sides, both from -1 to 1.</summary>
	static Vector3 Way( int face, float s, float t ) => face switch
	{
		0 => new( 1, -t, -s ),
		1 => new( -1, -t, s ),
		2 => new( s, 1, t ),
		3 => new( s, -1, -t ),
		4 => new( s, -t, 1 ),
		_ => new( -s, -t, -1 ),
	};

	static Vector3 Look( float[] pixels, int side, Vector3 d )
	{
		var a = d.Abs();
		var (face, s, t, most) = a.x >= a.y && a.x >= a.z ? d.x > 0 ? (0, -d.z, -d.y, a.x) : (1, d.z, -d.y, a.x)
			: a.y >= a.z ? d.y > 0 ? (2, d.x, d.z, a.y) : (3, d.x, -d.z, a.y)
			: d.z > 0 ? (4, d.x, -d.y, a.z) : (5, -d.x, -d.y, a.z);
		int px = Math.Clamp( (int)((s / most + 1) / 2 * side), 0, side - 1 ), py = Math.Clamp( (int)((t / most + 1) / 2 * side), 0, side - 1 );
		return Pixel( pixels, side, face, px, py );
	}

	static Vector3 Pixel( float[] pixels, int side, int face, int x, int y )
	{
		int at = ((face * side + y) * side + x) * 3;
		return new( pixels[at], pixels[at + 1], pixels[at + 2] );
	}

	/// <summary>One level's six sides below each other, three numbers a pixel.</summary>
	static float[] Level( ReadOnlySpan<byte> blocks, int side )
	{
		var level = new float[6 * side * side * 3];
		var pixels = new float[48];
		int across = Math.Max( 1, side / 4 );
		for ( int b = 0; b < 6 * across * across; b++ )
		{
			Block( blocks.Slice( b * 16, 16 ), pixels );
			int face = b / (across * across), left = b % across * 4, top = b / across % across * 4;
			for ( int y = 0; y < Math.Min( 4, side ); y++ )
				for ( int x = 0; x < Math.Min( 4, side ); x++ )
					pixels.AsSpan( (y * 4 + x) * 3, 3 ).CopyTo( level.AsSpan( ((face * side + top + y) * side + left + x) * 3 ) );
		}
		return level;
	}

	static readonly byte[] Weights = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

	/// <summary>
	/// A BC6H block. The maps' pictures only use the four of its fourteen kinds whose sixteen pixels lie on one line between
	/// two colours; others come out black.
	/// </summary>
	static void Block( ReadOnlySpan<byte> block, float[] pixels )
	{
		int kind = block[0] & 31, bit = 5;
		int Take( ReadOnlySpan<byte> from, int bits )
		{
			int value = 0;
			for ( int i = 0; i < bits; i++, bit++ ) value |= (from[bit >> 3] >> (bit & 7) & 1) << i;
			return value;
		}
		// How many of the first colour's bits stand among the second's, topmost first.
		int above = kind switch { 3 => 0, 7 => 1, 11 => 2, 15 => 6, _ => -1 };
		if ( above < 0 ) { Array.Clear( pixels ); return; }
		int whole = 10 + above, rest = 10 - above;
		Span<int> a = stackalloc int[3], b = stackalloc int[3];
		for ( int c = 0; c < 3; c++ ) a[c] = Take( block, 10 );
		for ( int c = 0; c < 3; c++ )
		{
			b[c] = Take( block, rest );
			for ( int i = whole - 1; i >= 10; i-- ) a[c] |= Take( block, 1 ) << i;
			// All but the plainest kind keep the second colour as a step from the first.
			if ( above > 0 ) b[c] = a[c] + (b[c] << 32 - rest >> 32 - rest) & (1 << whole) - 1;
		}
		int Full( int v ) => whole >= 15 || v == 0 ? v : v == (1 << whole) - 1 ? 0xFFFF : (v << 16) + 0x8000 >> whole;
		for ( int i = 0; i < 16; i++ )
		{
			int w = Weights[Take( block, i == 0 ? 3 : 4 )];
			for ( int c = 0; c < 3; c++ )
				pixels[i * 3 + c] = (float)BitConverter.UInt16BitsToHalf( (ushort)((Full( a[c] ) * (64 - w) + Full( b[c] ) * w + 32 >> 6) * 31 >> 6) );
		}
	}
}
