// Everything of a map that is plain and solid, as marathon.shader draws it, but with three materials, one with holes, one that light shines through and one with neither: the renderer keeps list
// entries for every material of every model. What each point is made of is a row of a table, and the row's number is the length of
// the point's normal, less one.
import sbox.surface.v1;
import sbox.material;

public struct MarathonMapVaryings
{
	public uint Number;
}

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common )]
public struct MarathonMap : ISurface
{
	typealias Varyings = MarathonMapVaryings;

	[Feature, AlphaTest] bool Cutout;
	[Feature, TwoSided] bool Through;     // light shines through, as marathon.shader's Leaf

	// Per row: the numbers of its textures (colour, normal, surface; 0 for none) and the layout of the last (see marathon.shader);
	// colour and glow; offset of the colour and roughness; metalness and the share of light that comes through; how metalness, smoothness and glow are scaled and offset.
	Texture2D Table;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Number = uint( round( length( v.ObjectNormal ) ) ) - 1;
		v.Normal = normalize( v.Normal );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		int row = int( i.Varyings.Number );
		float4 textures = Table.Load( int3( 0, row, 0 ) );
		float4 tint = Table.Load( int3( 1, row, 0 ) );
		float4 offset = Table.Load( int3( 2, row, 0 ) );

		float4 color = i.Sample( BindlessTexture2D( uint( textures.x ) ), i.Uv );
		o.Albedo = (color.rgb * tint.rgb + offset.rgb) * i.VertexTint.rgb;
		// Thin things vanish in the small mips. The engine makes up for it like this where it knows the texture.
		o.Opacity = Cutout ? color.a * (1.0 + max( i.MipLevel( BindlessTexture2D( uint( textures.x ) ) ), 0.0 ) * 0.25) : i.VertexTint.a;

		float3 normalTs = float3( 0, 0, 1 );
		if ( textures.y > 0.5 )
		{
			normalTs.xy = i.Sample( BindlessTexture2D( uint( textures.y ) ), i.Uv ).rg * 2.0 - 1.00392163;
			normalTs.z = sqrt( saturate( 1.0 - dot( normalTs.xy, normalTs.xy ) ) );
		}
		float3 along = ddx( i.Position ) * i.UvDdy.y - ddy( i.Position ) * i.UvDdx.y;
		along *= i.UvDdx.x * i.UvDdy.y - i.UvDdy.x * i.UvDdx.y < 0.0 ? -1.0 : 1.0;
		along -= i.Normal * dot( along, i.Normal );
		float length2 = dot( along, along );
		float3 tangentU = length2 > 1e-20 ? along / sqrt( length2 ) : normalize( cross( abs( i.Normal.z ) > 0.9 ? float3( 1, 0, 0 ) : float3( 0, 0, 1 ), i.Normal ) );
		o.Normal = TransformNormal( normalTs, i.Normal, tangentU, cross( i.Normal, tangentU ) );

		float4 fit = Table.Load( int3( 3, row, 0 ) );
		o.Roughness = offset.w;
		o.Metalness = fit.x;
		float glow = tint.w;
		if ( textures.z > 0.5 )
		{
			float4 s = i.Sample( BindlessTexture2D( uint( textures.z ) ), i.Uv );
			if ( textures.w > 2.5 )
			{
				float4 fits = Table.Load( int3( 4, row, 0 ) );
				o.Metalness = saturate( s.r * fit.z + fit.w );
				o.Roughness = clamp( 1.0 - (s.a * fits.x + fits.y), 0.05, 1.0 );
				glow = color.a * fits.z + fits.w;
			}
			else
			{
				o.Metalness = s.r;
				o.Roughness = max( 1.0 - s.g, 0.05 );
				glow = s.b;
			}
		}
		// What gives off light gives back less of the light that falls on it, so white holograms don't blind.
		float light = saturate( glow * 2.0 - 1.03 );
		o.Emission = o.Albedo * light * 1.5;
		o.Albedo *= 1.0 - light;
		o.AmbientOcclusion = saturate( glow * 2.0 + 0.03 );
		if ( Through )
		{
			o.Transmission = o.Albedo * saturate( fit.y * 2.0 );
			o.BackfaceTransmission = true;
		}
	}
}
