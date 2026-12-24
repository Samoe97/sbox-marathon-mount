namespace Marathon.Formats;

/// <summary>
/// Grass, plants and litter strewn over a stretch of ground (class 8080857D): one model whose parts are different
/// plants, and up to half a million places. The places are sorted by plant.
/// </summary>
internal sealed class PlantPatch
{
	/// <param name="Near">Up to how many metres away it has its finest level of detail, and <paramref name="Middle"/> its second; it is gone by <paramref name="End"/>.</param>
	public readonly record struct Plant( int First, int Count, float Near, float Middle, float End );

	public readonly List<Plant> Plants = new();
	/// <summary>The model (<see cref="GearModel"/>): a mesh for each of three levels of detail, with a part for each plant, by its variant.</summary>
	public uint Model;
	byte[] _places;
	Vector4 _scale, _offset;

	public static PlantPatch Read( byte[] d, Func<uint, byte[]> tag, Func<uint, byte[]> data )
	{
		var (holders, holder) = TigerArray.Of( d, 0x08 );
		var (edges, edge) = TigerArray.Of( d, 0x18 );
		if ( holders == 0 || edges < 2 || tag( TigerArray.U32( d, holder ) ) is not { Length: >= 0x40 } owner || tag( TigerArray.U32( owner, 0x30 ) ) is not { } sights
			|| tag( TigerArray.U32( d, 0x48 ) ) is not { Length: >= 0x14 } places || tag( TigerArray.U32( places, 0x0C ) ) is not { Length: >= 0x20 } sizes ) return null;
		var patch = new PlantPatch
		{
			Model = TigerArray.U32( owner, 0x08 ),
			_places = data( TigerArray.U32( places, 0x10 ) ) ?? [],
			_scale = new Vector4( TigerArray.Vector( sizes, 0 ), TigerArray.F( sizes, 0x0C ) ),
			_offset = new Vector4( TigerArray.Vector( sizes, 0x10 ), TigerArray.F( sizes, 0x1C ) ),
		};
		var (sightCount, sight) = TigerArray.Of( sights, 0x18 );
		for ( int i = 0; i < Math.Min( edges - 1, sightCount ); i++ )
		{
			int first = (int)TigerArray.U32( d, edge + i * 4 ), next = (int)TigerArray.U32( d, edge + i * 4 + 4 ), at = sight + i * 16;
			patch.Plants.Add( new( first, Math.Clamp( next, first, patch._places.Length / 16 ) - first, TigerArray.F( sights, at ), TigerArray.F( sights, at + 4 ), TigerArray.F( sights, at + 12 ) ) );
		}
		return patch;
	}

	/// <summary>A place, in metres: 16 bits each for where it is and its size, then 8 each for how it is turned.</summary>
	public Transform Place( int i )
	{
		int at = i * 16;
		float S( int c ) => BitConverter.ToInt16( _places, at + c * 2 ) / 32767f;
		float B( int c ) => _places[at + 8 + c] / 127.5f - 1;
		return new Transform( new Vector3( S( 0 ) * _scale.x + _offset.x, S( 1 ) * _scale.y + _offset.y, S( 2 ) * _scale.z + _offset.z ), new Rotation( B( 0 ), B( 1 ), B( 2 ), B( 3 ) ).Normal, S( 3 ) * _scale.w + _offset.w );
	}

	public const int VertexSize = 24;

	/// <summary>
	/// A vertex of the model: where it is, its place on the texture, and which way it faces. That is the X axis of a rotation
	/// kept as its three smaller numbers in 15 bits each; the top bits of the first two say which one was left out.
	/// </summary>
	public static (Vector3 Position, Vector3 Normal, Vector2 TexCoord) Vertex( GearModel model, byte[] vertices, int i )
	{
		int at = i * VertexSize;
		float S( int c ) => BitConverter.ToInt16( vertices, at + c * 2 ) / 32767f;
		int U( int c ) => BitConverter.ToUInt16( vertices, at + c * 2 );
		int missing = U( 6 ) >> 15 | U( 7 ) >> 15 << 1;
		Span<float> q = stackalloc float[4];
		float sum = 0;
		for ( int c = 0, k = 6; c < 4; c++ )
		{
			if ( c == missing ) continue;
			q[c] = ((U( k++ ) & 0x7FFF) / 32767f * 2 - 1) * 0.70710678f;
			sum += q[c] * q[c];
		}
		q[missing] = MathF.Sqrt( MathF.Max( 0, 1 - sum ) );
		return (new Vector3( S( 0 ) * model.PositionScale.X + model.PositionOffset.X, S( 1 ) * model.PositionScale.Y + model.PositionOffset.Y, S( 2 ) * model.PositionScale.Z + model.PositionOffset.Z ),
			new Rotation( q[0], q[1], q[2], q[3] ) * Vector3.Forward, new Vector2( S( 4 ) * model.UvScaleX + model.UvOffsetX, S( 5 ) * model.UvScaleY + model.UvOffsetY ));
	}
}
