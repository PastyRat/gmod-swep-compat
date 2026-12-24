// gmc_lens: what a sight shows through its glass. GMod sights are drawn over the whole screen and cut out by the lens
// (a stencil, or a glass material that samples the screen), so everything here is read by the pixel's place on the
// screen: a picture from a second camera, and up to six drawings (reticles, shadows) on top. GmcModels fills it in,
// as attributes of the lens's own renderer. Places are in screen heights from the middle of the screen, y up.
import sbox.surface.v1;

[Blend( BlendMode.Alpha ), NoDepthWrite, Translucent, ShaderFlag( "DoNotCastShadows" ), Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common )]
public struct GmcLens : ISurface
{
	[Sampler( Filter.Trilinear, Address.Clamp )] SamplerState LensClamp;

	[Attribute( "LensPicture" )] Texture2D LensPicture;
	[Attribute( "LensShape" )] float4 LensShape = float4( 1.777, 0, 0, 0 );      // screen aspect, behind the drawings (0 nothing, 1 picture, 2 black), darkness

	[Attribute( "Quad0Tex" )] Texture2D Quad0Tex;
	[Attribute( "Quad0At" )] float4 Quad0At = float4( 0, 0, 0, 0 );            // centre, used (2: its edge goes on outside it), additive
	[Attribute( "Quad0Turn" )] float4 Quad0Turn = float4( 1, 0, 0, 1 );        // from the screen to the drawing (-0.5 to 0.5)
	[Attribute( "Quad0Color" )] float4 Quad0Color = float4( 1, 1, 1, 1 );
	[Attribute( "Quad1Tex" )] Texture2D Quad1Tex;
	[Attribute( "Quad1At" )] float4 Quad1At = float4( 0, 0, 0, 0 );
	[Attribute( "Quad1Turn" )] float4 Quad1Turn = float4( 1, 0, 0, 1 );
	[Attribute( "Quad1Color" )] float4 Quad1Color = float4( 1, 1, 1, 1 );
	[Attribute( "Quad2Tex" )] Texture2D Quad2Tex;
	[Attribute( "Quad2At" )] float4 Quad2At = float4( 0, 0, 0, 0 );
	[Attribute( "Quad2Turn" )] float4 Quad2Turn = float4( 1, 0, 0, 1 );
	[Attribute( "Quad2Color" )] float4 Quad2Color = float4( 1, 1, 1, 1 );
	[Attribute( "Quad3Tex" )] Texture2D Quad3Tex;
	[Attribute( "Quad3At" )] float4 Quad3At = float4( 0, 0, 0, 0 );
	[Attribute( "Quad3Turn" )] float4 Quad3Turn = float4( 1, 0, 0, 1 );
	[Attribute( "Quad3Color" )] float4 Quad3Color = float4( 1, 1, 1, 1 );
	[Attribute( "Quad4Tex" )] Texture2D Quad4Tex;
	[Attribute( "Quad4At" )] float4 Quad4At = float4( 0, 0, 0, 0 );
	[Attribute( "Quad4Turn" )] float4 Quad4Turn = float4( 1, 0, 0, 1 );
	[Attribute( "Quad4Color" )] float4 Quad4Color = float4( 1, 1, 1, 1 );
	[Attribute( "Quad5Tex" )] Texture2D Quad5Tex;
	[Attribute( "Quad5At" )] float4 Quad5At = float4( 0, 0, 0, 0 );
	[Attribute( "Quad5Turn" )] float4 Quad5Turn = float4( 1, 0, 0, 1 );
	[Attribute( "Quad5Color" )] float4 Quad5Color = float4( 1, 1, 1, 1 );

	/// Puts one drawing over what is there: a colour and how much of the background it covers.
	static float4 Over( float4 below, float4 texel, float4 at, float4 color, float2 uv )
	{
		if ( at.z < 0.5 || at.z < 1.5 && any( abs( uv - 0.5 ) > 0.5 ) ) return below;
		float4 c = texel * color;
		if ( at.w > 0.5 ) return float4( below.rgb + c.rgb * c.a, max( below.a, saturate( max( c.r, max( c.g, c.b ) ) * c.a ) ) );
		return float4( lerp( below.rgb, c.rgb, c.a ), below.a + ( 1 - below.a ) * c.a );
	}

	static float2 Place( float2 p, float4 at, float4 turn )
	{
		float2 d = p - at.xy;
		return float2( dot( d, turn.xy ), dot( d, turn.zw ) ) + 0.5;
	}

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 projected = mul( i.WorldToProjection, float4( i.PositionFromOrigin, 0 ) );
		float2 p = projected.xy / projected.w * 0.5 * float2( LensShape.x, 1 );

		float4 c = float4( 0, 0, 0, 0 );
		if ( LensShape.y > 1.5 ) c = float4( 0, 0, 0, 1 );
		else if ( LensShape.y > 0.5 ) c = float4( pow( saturate( LensPicture.SampleLevel( LensClamp, float2( p.x + 0.5, 0.5 - p.y ), 0 ).rgb ), 2.2 ), 1 );      // the camera leaves gamma colours in its picture

		float2 uv = Place( p, Quad0At, Quad0Turn );
		c = Over( c, Quad0Tex.SampleLevel( LensClamp, uv, 0 ), Quad0At, Quad0Color, uv );
		uv = Place( p, Quad1At, Quad1Turn );
		c = Over( c, Quad1Tex.SampleLevel( LensClamp, uv, 0 ), Quad1At, Quad1Color, uv );
		uv = Place( p, Quad2At, Quad2Turn );
		c = Over( c, Quad2Tex.SampleLevel( LensClamp, uv, 0 ), Quad2At, Quad2Color, uv );
		uv = Place( p, Quad3At, Quad3Turn );
		c = Over( c, Quad3Tex.SampleLevel( LensClamp, uv, 0 ), Quad3At, Quad3Color, uv );
		uv = Place( p, Quad4At, Quad4Turn );
		c = Over( c, Quad4Tex.SampleLevel( LensClamp, uv, 0 ), Quad4At, Quad4Color, uv );
		uv = Place( p, Quad5At, Quad5Turn );
		c = Over( c, Quad5Tex.SampleLevel( LensClamp, uv, 0 ), Quad5At, Quad5Color, uv );

		c.rgb *= 1 - LensShape.z;
		o.Albedo = 0;
		o.Emission = c.a > 0 ? c.rgb / max( c.a, 0.001 ) : 0;
		o.Opacity = max( c.a, LensShape.z );
		o.Unlit = true;
		o.Fog = false;
	}

	/// The picture's own colours: nothing of the scene's light on top.
	public float4 Composite( float4 shaded, SurfaceOutput m, SurfaceInput i )
	{
		return float4( m.Emission, m.Opacity );
	}
}
