Shader "Penetration/Impact Mark"
{
    Properties { [HideInInspector] _Stamp("Style, variation, blast", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest LEqual
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Stamp;
            CBUFFER_END

            struct Input { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Output Vert(Input input)
            {
                Output result;
                result.position = TransformObjectToHClip(input.position.xyz);
                result.uv = input.uv;
                return result;
            }

            float Grain(float2 uv)
            {
                float2 cell = floor(uv);
                float2 t = frac(uv);
                t = t * t * (3.0 - 2.0 * t);
                float4 id = dot(cell, float2(83.23, 57.71)) + float4(0, 83.23, 57.71, 140.94);
                float4 n = frac(sin(id + _Stamp.y * 31.61) * 43758.54);
                return lerp(lerp(n.x, n.y, t.x), lerp(n.z, n.w, t.x), t.y);
            }

            half4 Frag(Output input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float seed = _Stamp.y * 6.283;
                float angle = atan2(p.y, p.x + .00001);
                float2 warp = float2(Grain(p * 3.9), Grain(p.yx * 4.8 + 9.0)) - .5;
                float low = Grain((p + .21 * warp) * 8.0);
                float grain = Grain((p + .13 * warp) * 34.0);
                float r = length(p) * (1.0 + .12 * sin(5.0 * angle + seed) +
                    .07 * sin(11.0 * angle - seed) + .28 * (low - .5));
                float soot = (1.0 - smoothstep(.44, 1.0, r)) * (.48 + .44 * low);
                half3 dark = half3(.04, .033, .027);
                half3 metal = lerp(half3(.16, .127, .095), half3(.56, .60, .56),
                    saturate(.52 + .42 * sin(angle + .9) + .34 * (grain - .5)));
                half3 color = dark;
                float alpha;

                if (_Stamp.x < .5)
                {
                    float cut = 1.0 - smoothstep(.21, .30, r);
                    float rim = smoothstep(.22, .34, r) * (1.0 - smoothstep(.40, .64, r + .17 * low));
                    color = lerp(dark, metal, rim * (.58 + .42 * grain));
                    float innerWall = smoothstep(.08, .30, r) * saturate(.45 - .65 * p.y + .35 * low);
                    half3 cavity = lerp(half3(.004, .0035, .003), half3(.076, .051, .028), innerWall);
                    color = lerp(color, cavity, cut);
                    alpha = max(max(cut * .99, rim * .96), soot * (.69 + .26 * _Stamp.z));
                }
                else if (_Stamp.x < 1.5)
                {
                    float chip = 1.0 - smoothstep(.33, .72, r + .20 * low);
                    float crease = (1.0 - smoothstep(.03, .20, abs(p.y + .12 * p.x + .13 * low))) * chip;
                    color = lerp(dark, metal * (.66 + .23 * grain), chip);
                    color *= .88 + .22 * p.y - .28 * crease;
                    float scoring = 1.0 - smoothstep(.14, .37, r + .18 * low);
                    color = lerp(color, lerp(dark * (.65 + .40 * grain), metal * .58, scoring), _Stamp.z);
                    alpha = lerp(max(chip * .92, soot * .47), max(scoring * .91, soot * .87), _Stamp.z);
                }
                else if (_Stamp.x < 2.5)
                {
                    float taper = pow(saturate(1.0 - abs(p.x)), .65);
                    float groove = abs(p.y - .13 * sin(p.x * 3.5 + seed) + (low - .5) * .14) / max(taper, .04);
                    float scratch = (1.0 - smoothstep(.11, .53, groove)) * smoothstep(0.0, .20, taper);
                    float ridge = (1.0 - smoothstep(.02, .18, abs(groove - .43))) * taper;
                    color = lerp(dark, metal, saturate(scratch * .83 + ridge));
                    alpha = max(scratch * .97 + ridge * .32, soot * .46);
                }
                else
                {
                    float ground = step(3.5, _Stamp.x);
                    float crater = 1.0 - smoothstep(.19, .68, r);
                    color = lerp(half3(.08, .067, .052), half3(.38, .30, .21), grain * (.54 + .20 * ground));
                    alpha = max(soot * (.46 + .28 * _Stamp.z), crater * (.67 + .14 * ground));
                }
                alpha *= 1.0 - smoothstep(.87, 1.0, max(abs(p.x), abs(p.y)));
                clip(alpha - .009);
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
