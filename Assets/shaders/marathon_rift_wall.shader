import sbox.surface.v1;

// The wall behind the curtains of Dire Marsh's anomaly, after the game's own shaders: next to black, with a faint light of its own that
// glitters, brighter near the ground, and a ragged edge where it ends. Every number is the material's.
public struct MarathonRiftWallVaryings
{
	public float2 FadeHeight;    // how far it has faded into the open, and how far above the ground it is, in metres
}

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common )]
public struct MarathonRiftWall : ISurface
{
	typealias Varyings = MarathonRiftWallVaryings;

	[Feature, AlphaTest, TwoSided] bool Cutout;

	Texture2D Depth;
	Texture2D Spots;
	Texture2D Ripples;
	Texture2D Wear;

	// Where a texture lies: scale and offset, and how fast the offset moves in a second.
	float4 DepthAt;  float2 DepthSpeed;
	float4 WearAt;  float2 WearSpeed;

	float DepthMetres;
	float Corner;          // how wide the change from one side's picture to the other's is
	float4 SpotsFit;       // a factor and an offset, then the least and the most
	float3 Light;
	float3 LightPlain;     // without a spot, and what a whole one adds
	float3 LightSpots;
	float2 LowHeight;      // up to where the ground makes it brighter, and gives it a light without colour
	float4 LowFit;
	float4 GroundFit;
	float4 Stir;           // the ripples that bend the edges: scale, amount and middle
	float4 TurnX;
	float4 TurnY;
	float4 WearFit;
	float WearShare;
	float4 AlongFit;
	float3 Whole;          // tint of what is whole, and of what is worn
	float3 Worn;
	float Strength;
	float3 Base;
	float Glitter;
	// The air before it: the sky's own colours without its clouds, and how much of the wall they hide.
	float3 HazeHigh;
	float3 HazeLow;
	float3 HazeGlow;
	float Haze;
	// The edge: factor and offset of how far it has faded, how much the wear takes, and how much it is stirred. Only one of the two materials ends.
	float4 Edge;
	float4 EdgeStir;

	static const float Metre = 39.37;
	static const float Reach = 15;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		// The mesh has no room for these: the way its tangent points and the length of its normal say them.
		values.FadeHeight = float2( atan2( v.ObjectTangent.y, v.ObjectTangent.x ) / 1.5707963, (length( v.ObjectNormal ) - 1.0) * Reach );
		v.Normal = normalize( v.Normal );
	}

	static float Fit( float value, float4 fit ) { return clamp( value * fit.x + fit.y, fit.z, fit.w ); }

	/// Pushed along by the ripples, several times.
	float2 Stirred( SurfaceInput<Varyings> i, float2 uv, float2 scale, float amount, int times )
	{
		for ( int n = 0; n < times; n++ )
		{
			float2 at = uv * scale;
			at = float2( dot( TurnX.xy, at ) + TurnX.z, dot( TurnY.xy, at ) + TurnY.z );
			uv += (i.SampleGrad( Ripples, at, i.UvDdx * scale, i.UvDdy * scale ).rg - Stir.w) * amount;
		}
		return uv;
	}

	float Spot( SurfaceInput<Varyings> i, float2 at, float2 atDdx, float2 atDdy, float2 slant )
	{
		float2 uv = at * DepthAt.xy + DepthAt.zw + frac( DepthSpeed * i.Time );
		float2 uvDdx = atDdx * DepthAt.xy, uvDdy = atDdy * DepthAt.xy;
		float2 deep = uv;
		for ( int n = 0; n < 4; n++ ) deep = uv - slant * DepthMetres * (1.0 - i.SampleGrad( Depth, deep, uvDdx, uvDdy ).r);
		return i.SampleGrad( Spots, deep, uvDdx, uvDdy ).r;
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float3 at = i.Position / Metre, atDdx = ddx( at ), atDdy = ddy( at );
		float3 along = ddx( i.Position ) * i.UvDdy.y - ddy( i.Position ) * i.UvDdx.y;
		along *= i.UvDdx.x * i.UvDdy.y - i.UvDdy.x * i.UvDdx.y < 0.0 ? -1.0 : 1.0;
		along -= i.Normal * dot( along, i.Normal );
		float length2 = dot( along, along );
		float3 tangentU = length2 > 1e-20 ? along / sqrt( length2 ) : normalize( cross( float3( 0, 0, 1 ), i.Normal ) + float3( 1e-4, 0, 0 ) );
		float3 tangentV = cross( i.Normal, tangentU );
		float2 slant = float2( dot( i.View, tangentU ), dot( i.View, tangentV ) ) / max( abs( dot( i.View, i.Normal ) ), 0.15 );

		float3 sides = abs( i.Normal ) / dot( abs( i.Normal ), 1.0 );
		sides = saturate( sides - max( sides.x, max( sides.y, sides.z ) ) + Corner );
		sides /= dot( sides, 1.0 );
		float spots = sides.x * Spot( i, at.yz, atDdx.yz, atDdy.yz, slant ) + sides.y * Spot( i, at.xz, atDdx.xz, atDdy.xz, slant ) + sides.z * Spot( i, at.xy, atDdx.xy, atDdy.xy, slant );
		spots = saturate( Fit( spots, SpotsFit ) );

		float height = i.Varyings.FadeHeight.y;
		float low = Fit( 1.0 - saturate( height / LowHeight.x ), LowFit );
		float ground = 1.0 - saturate( height / LowHeight.y );
		ground = Fit( ground * ground, GroundFit );

		float2 worn = Stirred( i, i.Uv, Stir.xy, Stir.z, 3 ) * WearAt.xy + WearAt.zw + frac( WearSpeed * i.Time );
		float left = saturate( Fit( saturate( 1.0 - abs( i.Uv.y ) ), AlongFit ) * (WearShare + 1.0) - Fit( i.SampleGrad( Wear, worn, i.UvDdx * WearAt.xy, i.UvDdy * WearAt.xy ).r, WearFit ) * WearShare );

		float3 color = Strength * (ground + Light * (LightPlain + LightSpots * spots) * low) * (left > 0.0 ? Whole : Worn);
		// Each point of the game's glitters by itself, up to the whole of Glitter; all together that is half of it.
		float glitter = 1.0 + Glitter * 0.5;
		float toSun = saturate( dot( i.View, i.SunDirection ) );
		float3 haze = lerp( HazeLow, HazeHigh, pow( saturate( -i.View.z ), 0.55 ) ) + HazeGlow * (0.45 * pow( toSun, 2.5 ) + 0.55 * pow( toSun, 14.0 ));

		float3 albedo = saturate( color + Base );
		o.Albedo = albedo * (1.0 - Haze);
		o.Emission = lerp( albedo * max( color.r, max( color.g, color.b ) ) * glitter, haze, Haze );
		o.Roughness = 1.0;
		o.Metalness = 0.0;
		o.Normal = i.Normal;
		o.Opacity = 1.0;
		if ( Cutout )
		{
			float2 edge = Stirred( i, i.Uv, EdgeStir.xy, EdgeStir.z, 4 ) * WearAt.xy + WearAt.zw + frac( WearSpeed * i.Time );
			o.Opacity = saturate( saturate( i.Varyings.FadeHeight.x * Edge.x + Edge.y ) * (Edge.z + 1.0) - (1.0 - i.SampleGrad( Wear, edge, i.UvDdx * WearAt.xy, i.UvDdy * WearAt.xy ).r) * Edge.z );
		}
	}
}
