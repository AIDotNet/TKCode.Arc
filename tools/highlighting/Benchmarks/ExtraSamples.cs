namespace TKCode.Arc.Highlighting.Benchmarks;

/// <summary>Short sources written here for the languages the Monarch engine got grammars for (fidelity and diff only).</summary>
public static class ExtraSamples
{
    public static readonly IReadOnlyDictionary<string, string> Texts = new Dictionary<string, string>
    {
        ["tsx"] = """
            import { useState } from "react";
            import type { Item } from "./types";

            interface Props {
              title: string;
              items: Item[];
              onSelect?: (item: Item) => void;
            }

            export function ItemList({ title, items, onSelect }: Props) {
              const [query, setQuery] = useState<string>("");
              const shown = items.filter((item) => item.name.includes(query));
              return (
                <section className="list" aria-label={title}>
                  <h2>{title}</h2>
                  <input value={query} onChange={(e) => setQuery(e.target.value)} />
                  {shown.length === 0 ? (
                    <p className="empty">No items</p>
                  ) : (
                    <ul>
                      {shown.map((item) => (
                        <li key={item.id} onClick={() => onSelect?.(item)}>
                          <Badge tone="info">{item.count}</Badge> {item.name}
                        </li>
                      ))}
                    </ul>
                  )}
                </section>
              );
            }
            """,
        ["makefile"] = """
            # Build the demo
            CC := gcc
            CFLAGS ?= -O2 -Wall
            SRC = $(wildcard src/*.c)
            OBJ = $(patsubst %.c,%.o,$(SRC))

            .PHONY: all clean

            all: app

            app: $(OBJ)
            	@echo "linking $@"
            	$(CC) $(CFLAGS) -o $@ $^

            %.o: %.c
            	$(CC) $(CFLAGS) -c $< -o $@

            ifdef DEBUG
            CFLAGS += -g
            endif

            clean:
            	rm -f $(OBJ) app
            """,
        ["latex"] = """
            \documentclass[11pt]{article}
            \usepackage{amsmath}
            % A short document
            \begin{document}
            \section{Introduction}
            We study $f(x) = x^2$ and \textbf{prove} that
            \begin{equation}
              \int_0^1 f(x)\,dx = \frac{1}{3}.
            \end{equation}
            See \cite{knuth84} and Section~\ref{sec:intro}.
            \end{document}
            """,
        ["groovy"] = """
            plugins {
                id 'java'
            }

            def version = "1.2.${System.getenv('BUILD') ?: 0}"

            class Greeter {
                String name
                String greet() { "Hello, $name" }
            }

            dependencies {
                implementation 'org.slf4j:slf4j-api:2.0.9'
                testImplementation "junit:junit:4.13.2"
            }

            println new Greeter(name: 'Arc').greet()
            """,
        ["hlsl"] = """
            cbuffer PerFrame : register(b0)
            {
                float4x4 viewProjection;
                float3 lightDirection;
            };

            Texture2D albedo : register(t0);
            SamplerState linearSampler : register(s0);

            struct VSOutput
            {
                float4 position : SV_Position;
                float2 uv : TEXCOORD0;
            };

            float4 PSMain(VSOutput input) : SV_Target
            {
                float4 color = albedo.Sample(linearSampler, input.uv);
                return saturate(color * 1.5f);
            }
            """,
        ["toml"] = """
            # Project settings
            [package]
            name = "arc-demo"
            version = "0.1.0"
            edition = 2021
            authors = ["Arc <arc@example.com>"]

            [dependencies]
            serde = { version = "1.0", features = ["derive"] }

            [[bin]]
            name = "demo"
            enabled = true
            released = 2024-05-01T10:00:00Z
            """,
        ["x86asm"] = """
            section .data
            msg db "Hello", 10, 0
            len equ $ - msg

            section .text
            global _start

            _start:
                mov rax, 1          ; write
                mov rdi, 1
                lea rsi, [rel msg]
                mov rdx, len
                syscall
                xor edi, edi
                mov eax, 60         ; exit
                syscall
            """,
        ["shaderlab"] = """
            Shader "Unlit/Tint"
            {
                Properties
                {
                    _MainTex ("Texture", 2D) = "white" {}
                    _Color ("Tint", Color) = (1, 1, 1, 1)
                }
                SubShader
                {
                    Tags { "RenderType"="Opaque" }
                    Pass
                    {
                        CGPROGRAM
                        #pragma vertex vert
                        #pragma fragment frag
                        sampler2D _MainTex;
                        fixed4 _Color;
                        fixed4 frag(v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * _Color; }
                        ENDCG
                    }
                }
            }
            """,
    };
}
