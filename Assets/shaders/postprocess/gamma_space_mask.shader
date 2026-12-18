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

RenderState( BlendEnable, true );
RenderState( SrcBlend, ZERO );
RenderState( DstBlend, INV_DEST_ALPHA );
RenderState( SrcBlendAlpha, ZERO );
RenderState( DstBlendAlpha, ONE );

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	return 0.0;
}
