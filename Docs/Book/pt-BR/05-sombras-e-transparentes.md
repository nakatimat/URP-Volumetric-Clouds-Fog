# 5. Sombra das nuvens e névoa nos transparentes

[Anterior](04-nevoa.md) · [Índice](README.md) · [Próximo](06-problemas-e-correcoes.md)

## Sombra das nuvens

A URP permite um **cookie** na luz principal: uma textura que filtra a luz do sol. Os materiais da URP e o terreno já respeitam o cookie
sozinhos. Então basta desenhar nele as nuvens.

Cada pixel da textura (512², cobrindo 6 km) é **um raio que vai em direção ao sol**. O shader atravessa a camada de nuvens em 12 passos,
usando a mesma função de densidade do céu (sem o detalhe fino), e grava quanta luz passa:

```hlsl
origin -= toSun * (origin.y / toSun.y);          // o ponto do chão deste raio
origin.xz *= _CloudsShadowSetup.w;               // manchas menores que as nuvens, se pedido
float start = bottom / toSun.y;
// ... soma a densidade ...
float through = exp(-depth * Extinction * 2.0 * _CloudsLight.z);
return lerp(1.0, through, força * altura);
```

A névoa também lê o cookie, então o ar escurece sob uma nuvem. Um shader próprio usa `SampleMainLightCookie(positionWS)` com a
keyword `_LIGHT_COOKIES`.

## Névoa nos transparentes

A névoa é aplicada usando a **profundidade da cena**, e um vidro não escreve profundidade. Desenhada depois dele, ela usava a distância
do que estava **atrás** do vidro: um vidro perto, com uma montanha atrás, ficava enevoado como a montanha.

A correção tem duas partes:

1. A névoa passa a ser desenhada **antes** dos transparentes, e a grade integrada fica disponível como textura global.
2. Cada shader transparente lê a grade **na própria distância**:

```hlsl
#include "Assets/_Nakatimat/CloudsFog/Shaders/FogTransparent.hlsl"
color.rgb = ApplyVolumetricFog(color.rgb, input.positionCS, input.positionWS);
```

Coisas aditivas (brilhos) usam `ApplyVolumetricFogAdditive`: elas só enfraquecem, porque a luz da névoa já está na tela atrás delas.

**O preço:** um shader transparente que não chama a função fica sem névoa. Há dois exemplos prontos (`nakatimat/Fog/Particle` e
`nakatimat/Fog/Glass`), e a opção `Before Transparents` volta ao comportamento antigo.

### Como foi conferido

Um quadrado preto **sólido** e um preto **transparente**, na mesma distância, devem receber a mesma névoa (valores de brilho, numa
névoa grossa de teste):

| Distância | Sólido | Transparente |
|---|---|---|
| 5 m | 0,028 | 0,038 |
| 20 m | 0,081 | 0,087 |
| 70 m | 0,121 | 0,122 |

A pequena diferença de perto é o reflexo que o próprio vidro tem.
