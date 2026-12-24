import sbox.surface.v1;

// Water, after the game's own shader: a body colour that depends on how steeply it is looked at, two layers of the same
// waves, clear only where it is a few centimetres deep. How fast the waves run is the mount's own.
public struct MarathonWater : ISurface
{
	[Feature, Blend( BlendMode.Alpha )] bool Blended;
	Texture2D Waves;
	float3 Steep;        // looked at from above
	float3 Shallow;      // and from the side
	float Height = 0.1;  // of the waves, as the game's shaders give it

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		const float Metre = 39.37;
		float2 at = i.Position.xy / Metre;
		float2 ddxAt = ddx( at ), ddyAt = ddy( at );
		float2 one = i.SampleGrad( Waves, at / 7.0 + i.Time * float2( 0.010, 0.006 ), ddxAt / 7.0, ddyAt / 7.0 ).xy;
		float2 two = i.SampleGrad( Waves, at.yx / 4.3 - i.Time * float2( 0.007, 0.012 ), ddxAt.yx / 4.3, ddyAt.yx / 4.3 ).yx;
		float2 slope = (one + two - 1.0) * Height;
		// From far off the waves are smaller than a pixel.
		slope /= 1.0 + i.ViewDistance / (60.0 * Metre);
		o.Normal = normalize( float3( slope, 1.0 ) );

		float facing = saturate( dot( o.Normal, i.View ) );
		o.Albedo = lerp( Steep, Shallow, saturate( 1.0 - facing * facing ) );
		o.Roughness = 0.06;
		o.Metalness = 0;
		o.ScreenReflections = false;

		float away = i.ViewDistance / Metre;
		float deep = max( distance( i.ScenePosition, i.Position ) / Metre * facing, 0.0 );
		o.Opacity = i.Skybox ? 1.0 : 1.0 - exp2( -max( away, 1.0 ) * 10.0 * deep );
	}
}
