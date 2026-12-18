#include "sbox/pass.slangh"

Mode( Default );
Mode( Forward );

#include "sbox/post/shared.slangh"

struct VertexInput
{
	float3 vPositionOs : POSITION < Semantic( PosXyz ); >;
	float2 vTexCoord : TEXCOORD0 < Semantic( LowPrecisionUv ); >;
};

struct PixelInput
{
	float2 uv : TEXCOORD0;

	float4 vPositionSs : SV_Position;
};

[shader( "vertex" )] PixelInput MainVs( VertexInput i )
{
	PixelInput o;

	o.vPositionSs = float4( i.vPositionOs.xy, 0.0f, 1.0f );
	o.uv = i.vTexCoord;

	return o;
}

#include "sbox/post/common.slangh"

Texture2D g_tColorBuffer < Attribute( "ColorBuffer" ); >;
Texture2D g_tGammaBuffer < Attribute( "GammaBuffer" ); >;

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	float4 color = g_tColorBuffer.Load( int3( i.vPositionSs.xy - g_vViewportOffset, 0 ) );
	float coverage = 1.0 - saturate( color.a );

	if ( coverage >= 1.0 )
		return float4( SrgbGammaToLinear( saturate( color.rgb ) ), 1.0 );

	if ( coverage <= 0.0 )
		return float4( color.rgb, 1.0 );

	float3 gamma = g_tGammaBuffer.Load( int3( i.vPositionSs.xy - g_vViewportOffset, 0 ) ).rgb;

	return float4( SrgbGammaToLinear( saturate( gamma / coverage ) ) * coverage + ( color.rgb - gamma ), 1.0 );
}
