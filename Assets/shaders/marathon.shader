// Marathon's own texture maps, read as the game stores them, so nothing has to be repacked when a model loads.
//   Color   - albedo; on a sheet of markings, alpha lays them over BaseColor.
//   Normal  - tangent-space normal, xyz in rgb.
//   Surface - gear (SurfaceLayout 0): metalness in red, smoothness in alpha.
//             environment (SurfaceLayout 1): smoothness in red, ambient occlusion in green.
//             baked (SurfaceLayout 2): metalness, smoothness, and glow: light above a half, occlusion below.
//             fitted (SurfaceLayout 3): metalness from red, smoothness from alpha and glow from Color's alpha, each scaled and offset.
import sbox.surface.v1;

public struct MarathonVaryings
{
	public float Shade;    // what is left of the light among other plants
};

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common )]
public struct MarathonSurface : ISurface
{
	typealias Varyings = MarathonVaryings;

	[Feature, AlphaTest] bool Cutout;
	[Feature, Blend( BlendMode.Alpha )] bool Blended;
	[Feature, TwoSided] bool Leaf;     // light shines through: seen from both sides, and lit from behind
	[Feature] bool Sways;              // grass and plants, bent by the wind the more the higher above their place
	[Opacity] Texture2D Color;
	Texture2D Normal;
	Texture2D Surface;

	float3 BaseColor = float3( 1, 1, 1 );
	float3 BaseOffset = float3( 0, 0, 0 );
	float BaseGlow = 0.5;
	float BaseRoughness = 0.6;
	float BaseMetalness = 0;
	float HasNormal;
	float HasSurface;
	float SurfaceLayout;
	float2 MetalFit;
	float2 SmoothFit;
	float2 GlowFit;
	float MarkingSheet;
	float GlowStrength = 1.5;
	float NoTangents;     // the mesh has none: they are worked out from how the texture lies on the screen
	float OpacityInRed;
	float OpacityScale;
	float OpacityOffset = 1;
	float Pane;          // 1 for panes of glass: clearer looked at straight on than at a slant. The mount's own, the opacity is baked for one angle
	float Translucency;   // the share of light that comes through a leaf, as the game's shaders give it

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, i.Uv );
		float3 albedo = MarkingSheet > 0.5 ? lerp( BaseColor, color.rgb, color.a ) : color.rgb * BaseColor + BaseOffset;
		o.Albedo = albedo * i.VertexTint.rgb;
		if ( Sways ) o.Albedo *= i.Varyings.Shade;
		o.Opacity = Cutout ? color.a : i.VertexTint.a;
		if ( Blended ) o.Opacity = saturate( (OpacityInRed > 0.5 ? color.r : color.a) * OpacityScale + OpacityOffset ) * i.VertexTint.a;

		float3 normalTs = float3( 0, 0, 1 );
		if ( HasNormal > 0.5 )
		{
			normalTs.xy = i.Sample( Normal, i.Uv ).rg * 2.0 - 1.00392163;
			normalTs.z = sqrt( saturate( 1.0 - dot( normalTs.xy, normalTs.xy ) ) );
		}
		float3 tangentU = i.TangentU, tangentV = i.TangentV;
		if ( NoTangents > 0.5 )
		{
			float3 along = ddx( i.Position ) * i.UvDdy.y - ddy( i.Position ) * i.UvDdx.y;
			along *= i.UvDdx.x * i.UvDdy.y - i.UvDdy.x * i.UvDdx.y < 0.0 ? -1.0 : 1.0;
			along -= i.Normal * dot( along, i.Normal );
			float length2 = dot( along, along );
			tangentU = length2 > 1e-20 ? along / sqrt( length2 ) : normalize( cross( abs( i.Normal.z ) > 0.9 ? float3( 1, 0, 0 ) : float3( 0, 0, 1 ), i.Normal ) );
			tangentV = cross( i.Normal, tangentU );
		}
		o.Normal = TransformNormal( normalTs, i.Normal, tangentU, tangentV );

		if ( Pane > 0.5 )
		{
			float slant = 1.0 - saturate( abs( dot( o.Normal, i.View ) ) );
			o.Opacity *= lerp( 0.4, 1.0, slant * slant * slant );
		}

		o.Roughness = BaseRoughness;
		o.Metalness = BaseMetalness;
		float glow = BaseGlow;
		if ( HasSurface > 0.5 )
		{
			float4 s = i.Sample( Surface, i.Uv );
			if ( SurfaceLayout < 0.5 )
			{
				o.Roughness = max( 1.0 - s.a, 0.05 );
				o.Metalness = s.r;
			}
			else if ( SurfaceLayout < 1.5 )
			{
				o.Roughness = max( 1.0 - s.r, 0.05 );
				o.AmbientOcclusion = s.g;
			}
			else if ( SurfaceLayout > 2.5 )
			{
				o.Metalness = saturate( s.r * MetalFit.x + MetalFit.y );
				o.Roughness = clamp( 1.0 - (s.a * SmoothFit.x + SmoothFit.y), 0.05, 1.0 );
				glow = color.a * GlowFit.x + GlowFit.y;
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
		o.Emission = o.Albedo * light * GlowStrength;
		o.Albedo *= 1.0 - light;
		if ( SurfaceLayout > 1.5 ) o.AmbientOcclusion = saturate( glow * 2.0 + 0.03 );
		if ( Leaf )
		{
			// The game's plants are lit more like the ground they stand on the further off they are, by a fiftieth a metre up to three quarters.
			if ( Sways ) o.Normal = normalize( lerp( o.Normal, float3( 0, 0, 1 ), 0.75 * saturate( i.ViewDistance / (50.0 * 39.37) ) ) );
			o.Transmission = o.Albedo * Translucency;
			// Under a low sun whole canopies would glitter. The mount's own.
			o.Roughness = lerp( o.Roughness, 1.0, 0.6 );
			o.BackfaceTransmission = true;
			// Thin blades melt away in the small mips: let more of them stand far off.
			if ( Cutout ) o.Opacity *= i.AlphaReference / lerp( i.AlphaReference, 0.3, saturate( (i.ViewDistance - 400.0) / 1600.0 ) );
		}
	}

	static float Chance( float2 at ) { return frac( sin( dot( at, float2( 12.9898, 78.233 ) ) ) * 43758.5453 ); }

	// The wind is the mount's own: gusts that run over the ground, and a quicker flutter.
	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Shade = 1;
		if ( !Sways ) return;
		float height = max( v.Position.z - v.ObjectOrigin.z, 0.0 );
		// Blades stand in each other's shade near the ground, and whole patches are darker than others, some 10 m across. The mount's own.
		float2 place = v.ObjectOrigin.xy / 400.0, cell = floor( place ), part = smoothstep( 0.0, 1.0, place - cell );
		float patchy = lerp( lerp( Chance( cell ), Chance( cell + float2( 1, 0 ) ), part.x ), lerp( Chance( cell + float2( 0, 1 ) ), Chance( cell + 1.0 ), part.x ), part.y );
		values.Shade = lerp( 0.35, 1.0, saturate( height / 16.0 ) ) * lerp( 0.45, 1.0, patchy );
		float2 wind = float2( 0.8, 0.6 );
		float along = dot( v.ObjectOrigin.xy, wind );
		float gust = sin( v.Time * 1.1 - along * 0.006 ) * 0.5 + sin( v.Time * 0.37 - along * 0.0021 ) * 0.5 + 0.5;
		float flutter = sin( v.Time * 3.7 + dot( v.Position.xy, float2( 0.11, 0.13 ) ) + along * 0.05 );
		// A knee-high blade moves some 5 cm, and nothing over 15.
		float bend = min( height * height * 0.003, 6.0 );
		v.Position.xy += wind * bend * gust + float2( -wind.y, wind.x ) * bend * flutter * 0.25;
	}
}
