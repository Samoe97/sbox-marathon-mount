import sbox.surface.v1;

// Dire Marsh's anomaly, after the game's own shader: what is behind it seen through ripples, tinted by two layers of the same
// colours that lie at different depths, with a glow that runs down it. Every number is the material's.
public struct MarathonRiftVaryings
{
	public float Fade;    // how far it has faded into the open, painted on the mesh
}

[Translucent, VertexLayout( VertexLayout.Common ), ShaderFlag( "translucent" ), ShaderFlag( "bWantsFBCopyTexture" )]
public struct MarathonRift : ISurface
{
	typealias Varyings = MarathonRiftVaryings;

	[Engine( EngineResource.FrameBufferCopy )] Texture2D RiftFrameBufferCopy;
	[Sampler( Filter.Trilinear, Address.Mirror )] SamplerState RiftMirror;

	[Feature, Blend( BlendMode.Alpha )] bool Blended;
	Texture2D Streaks;
	Texture2D Wear;
	Texture2D Push;
	[Srgb] Texture2D Colors;
	Texture2D Ripples;
	Texture2D Mist;

	// Where each layer of a texture lies: scale and offset, and how fast the offset moves in a second.
	float4 StreaksAt;  float2 StreaksSpeed;
	float4 StreaksWearAt;  float2 StreaksWearSpeed;
	float4 PushAt;  float2 PushSpeed;
	float4 NearAt;  float2 NearSpeed;
	float4 FarAt;  float2 FarSpeed;
	float4 MistRipplesAt;  float2 MistRipplesSpeed;
	float4 MistAt;  float2 MistSpeed;
	float4 BehindAt;  float2 BehindSpeed;
	float4 WearAt;  float2 WearSpeed;
	float4 RipplesAt;  float2 RipplesSpeed;

	float4 StreaksFit;     // a factor and an offset, then the least and the most
	float3 StreaksColor;
	float2 StreaksShare;   // how much of the wear is taken off, and how much light there is
	float2 StreaksRange;   // over the distance: a factor and an offset
	float Sharpness;       // of the change from one side's picture to the other's
	float3 PushFit;        // the middle of the texture, and metres
	float2 Depths;         // of the two layers of colours, in metres
	float FarPower;
	float3 HueSaturationValue;
	float2 Contrast;
	float4 MistFit;
	float3 MistColor;
	float MistShare;
	float2 MistRipples;
	float2 RipplesFit;
	float3 Least;          // what is added to the tint
	float3 Light;          // what it gives off by itself
	float4 Bend;           // how far the ripples shift what is behind: from afar, from near, and over the distance a factor and an offset
	float2 BendMiddle;
	float3 Bright;
	float4 FadeFit;
	float4 WearFit;
	float WearShare;
	// The air before it: the sky's own colours without its clouds, and how much of the curtain they hide.
	float3 HazeHigh;
	float3 HazeLow;
	float3 HazeGlow;
	float Haze;

	static const float Metre = 39.37;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		// The mesh has no room for a colour of its own: the way its tangent points says it.
		values.Fade = atan2( v.ObjectTangent.y, v.ObjectTangent.x ) / 1.5707963;
	}

	static float2 Place( float2 at, float4 scaleOffset, float2 speed, float time ) { return at * scaleOffset.xy + scaleOffset.zw + frac( speed * time ); }

	static float Fit( float value, float4 fit ) { return clamp( value * fit.x + fit.y, fit.z, fit.w ); }

	static float3 Hsv( float3 c )
	{
		float4 p = c.g < c.b ? float4( c.bg, -1.0, 2.0 / 3.0 ) : float4( c.gb, 0.0, -1.0 / 3.0 );
		float4 q = c.r < p.x ? float4( p.xyw, c.r ) : float4( c.r, p.yzx );
		float d = q.x - min( q.w, q.y );
		return float3( abs( q.z + (q.w - q.y) / (6.0 * d + 1e-10) ), d / (q.x + 1e-10), q.x );
	}

	static float3 Rgb( float3 c ) { return (saturate( abs( frac( c.x + float3( 1.0, 2.0 / 3.0, 1.0 / 3.0 ) ) * 6.0 - 3.0 ) - 1.0 ) * c.y + 1.0 - c.y) * c.z; }

	/// The colours, laid on from one side. at: along it and up, in metres.
	float3 Side( SurfaceInput<Varyings> i, float2 at, float2 atDdx, float2 atDdy, float2 slant )
	{
		float4 push = i.SampleGrad( Push, Place( at, PushAt, PushSpeed, i.Time ), atDdx * PushAt.xy, atDdy * PushAt.xy );
		float2 pushed = at + (push.rg - PushFit.xy) * PushFit.z;
		float3 near = i.SampleGrad( Colors, Place( pushed - slant * Depths.x, NearAt, NearSpeed, i.Time ), atDdx * NearAt.xy, atDdy * NearAt.xy ).rgb;
		float3 far = i.SampleGrad( Colors, Place( pushed - slant * Depths.y, FarAt, FarSpeed, i.Time ), atDdx * FarAt.xy, atDdy * FarAt.xy ).rgb;
		float3 both = saturate( pow( max( far, 1e-6 ), FarPower ) * near );
		return Rgb( saturate( Hsv( both ) + HueSaturationValue ) );
	}

	float3 Behind( SurfaceInput<Varyings> i, float2 uv, float2 scale, float bend )
	{
		float2 shift = (i.SampleGrad( Ripples, uv, i.UvDdx * scale, i.UvDdy * scale ).rg - BendMiddle) * bend;
		return RiftFrameBufferCopy.SampleLevel( RiftMirror, (i.ScreenUv + shift) * i.FrameBufferUvScale, 0 ).rgb;
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float3 at = i.Position / Metre, atDdx = ddx( at ), atDdy = ddy( at );
		float away = i.ViewDistance / Metre;

		float3 along = ddx( i.Position ) * i.UvDdy.y - ddy( i.Position ) * i.UvDdx.y;
		along *= i.UvDdx.x * i.UvDdy.y - i.UvDdy.x * i.UvDdx.y < 0.0 ? -1.0 : 1.0;
		along -= i.Normal * dot( along, i.Normal );
		float length2 = dot( along, along );
		float3 tangentU = length2 > 1e-20 ? along / sqrt( length2 ) : normalize( cross( float3( 0, 0, 1 ), i.Normal ) + float3( 1e-4, 0, 0 ) );
		float3 tangentV = cross( i.Normal, tangentU );

		float2 ripples = i.SampleGrad( Ripples, Place( i.Uv, RipplesAt, RipplesSpeed, i.Time ), i.UvDdx * RipplesAt.xy, i.UvDdy * RipplesAt.xy ).rg * RipplesFit.x + RipplesFit.y;
		float3 normal = normalize( tangentU * ripples.x + tangentV * ripples.y + i.Normal * sqrt( saturate( 1.0 - dot( ripples, ripples ) ) ) );

		float facing = dot( i.View, i.Normal );
		float2 slant = float2( dot( i.View, tangentU ), dot( i.View, tangentV ) ) / max( abs( facing ), 0.05 );
		float3 sides = pow( abs( normal ), Sharpness );
		sides /= dot( sides, 1.0 );
		float3 tint = Side( i, at.yz, atDdx.yz, atDdy.yz, slant ) * sides.x + Side( i, at.xz, atDdx.xz, atDdy.xz, slant ) * sides.y;
		tint = saturate( tint * Contrast.x + Contrast.y );

		float2 stirred = MistRipples * (i.SampleGrad( Ripples, Place( at.xy, MistRipplesAt, MistRipplesSpeed, i.Time ), atDdx.xy * MistRipplesAt.xy, atDdy.xy * MistRipplesAt.xy ).b - BendMiddle.x);
		float mist = Fit( i.SampleGrad( Mist, Place( at.xz, MistAt, MistSpeed, i.Time ) + stirred, atDdx.xz * MistAt.xy, atDdy.xz * MistAt.xy ).r, MistFit );
		tint = lerp( tint, mist + MistColor, MistShare ) + Least;

		float streaks = Fit( i.SampleGrad( Streaks, Place( i.Uv, StreaksAt, StreaksSpeed, i.Time ), i.UvDdx * StreaksAt.xy, i.UvDdy * StreaksAt.xy ).r, StreaksFit );
		float worn = i.SampleGrad( Wear, Place( i.Uv, StreaksWearAt, StreaksWearSpeed, i.Time ), i.UvDdx * StreaksWearAt.xy, i.UvDdy * StreaksWearAt.xy ).r;
		streaks = saturate( streaks * (StreaksShare.x + 1.0) * StreaksShare.y - worn * StreaksShare.x ) * saturate( away * StreaksRange.x + StreaksRange.y );

		float bend = lerp( Bend.x, Bend.y, saturate( away * Bend.z + Bend.w ) );
		float2 uv = Place( i.Uv, BehindAt, BehindSpeed, i.Time );
		float3 behind = Behind( i, uv, BehindAt.xy, bend );
		float2 scale = BehindAt.xy * BehindAt.xy;
		behind += Behind( i, Place( uv, BehindAt, BehindSpeed, i.Time ), scale, bend );
		behind += Behind( i, Place( Place( uv, BehindAt, BehindSpeed, i.Time ), BehindAt, BehindSpeed, i.Time ), scale * BehindAt.xy, bend );

		float fade = Fit( i.Varyings.Fade, FadeFit );
		float wear = Fit( i.SampleGrad( Wear, Place( at.xy, WearAt, WearSpeed, i.Time ), atDdx.xy * WearAt.xy, atDdy.xy * WearAt.xy ).r, WearFit );

		o.Unlit = true;
		o.Albedo = 0;
		float toSun = saturate( dot( i.View, i.SunDirection ) );
		float3 haze = lerp( HazeLow, HazeHigh, pow( saturate( -i.View.z ), 0.55 ) ) + HazeGlow * (0.45 * pow( toSun, 2.5 ) + 0.55 * pow( toSun, 14.0 ));
		o.Emission = lerp( Bright * (tint * (behind / 3.0 + Light) + StreaksColor * streaks), haze, Haze );
		o.Opacity = saturate( fade * (WearShare + 1.0) - wear * WearShare ) * i.VertexTint.a;
		o.Normal = normal;
		o.ScreenReflections = false;
	}
}
