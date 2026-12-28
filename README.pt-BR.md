# URP Volumetric Clouds & Fog

## TRAGA O HDRP DA UNITY PARA O SEU PROJETO URP!

*Nuvens e névoa volumétricas no estilo do HDRP, escritas do zero para URP. Sem código do HDRP; sem vínculo com a Unity.*

Nuvens e névoa volumétricas com raymarching para **Unity 6 (6000.3) + URP 17.3**, em Render Graph.

[English](README.md) · [**Site com demonstrações**](https://nakatimat.github.io/URP-Volumetric-Clouds-Fog/pt/) · [**Documento técnico**](https://github.com/nakatimat/URP-Volumetric-Clouds-Fog/wiki)

![Nuvens e névoa com sol baixo](Docs/Images/colonnade.png)

![Luz dentro das colunas](Docs/Images/interior.png)

## O que tem

**Nuvens**
- Uma camada entre duas altitudes, iluminada pela luz principal e pela ambiente, então acompanha a hora do dia.
- Climas (Clear, Fair, Cloudy, Overcast, Storm) com transição suave por código.
- Aproximação de espalhamento múltiplo, borda prateada, vento e níveis de qualidade.
- Formas arredondadas com erosão de detalhe, suavizadas entre quadros.
- Sombras das nuvens que andam pelo chão e pela névoa.

**Névoa**
- Feixes de luz feitos pelas sombras da luz principal.
- Luzes pontuais e spots brilham na névoa (Forward+).
- Queda por altura, bancos de névoa que se movem e filtro que respeita a profundidade.
- God rays opcionais em screen space, que somem atrás de objetos e nuvens.
- Objetos transparentes recebem a névoa da própria distância.
- Uma névoa baixa que os corpos empurram, e que pulos e golpes fazem rolar em ondas.
- `Max Brightness` impede que nuvens e névoa estourem no branco, com ou sem tonemapping.

## Instalar

O projeto é o próprio código fonte. Clone o repositório, abra na Unity 6000.3 e carregue `Assets/Scenes/Demo.unity`.

```
git clone https://github.com/nakatimat/URP-Volumetric-Clouds-Fog.git
```

Para usar no seu jogo, copie a pasta `Assets/_Nakatimat/CloudsFog` para o seu projeto URP e altere o que quiser.

## Usar

1. No asset do Renderer do URP, adicione **Volumetric Clouds Renderer Feature** e/ou **Volumetric Fog Renderer Feature**.
2. Num Volume global, adicione **nakatimat > Volumetric Clouds** e/ou **nakatimat > Volumetric Fog**.
3. Marque a caixa de override de cada valor que quiser mudar.

Clima por código:

```csharp
// Componente CloudsWeather no mesmo GameObject do Volume
Clouds.CloudsWeather.Instance.SetWeather(Clouds.CloudsWeatherType.Storm, 20f);
```

Qualidade num menu gráfico:

```csharp
Clouds.CloudsQuality.Level = Clouds.CloudsQualityLevel.Medium;
```

## Sombra das nuvens

As nuvens sombreiam o chão e a névoa pelo cookie de luz do sol, então os materiais da URP e o terreno acompanham sozinhos. No Volume
das nuvens, `Shadow Strength` define o quanto escurece (0 desliga) e `Shadow Size` o tamanho das manchas: 0 acompanha as nuvens do céu.
Um mapa pequeno pode pedir nuvens menores (`Cloud Size`), ou manchas de tamanho próprio, que deixam de combinar com o céu.

Shaders próprios leem com `SampleMainLightCookie(positionWS)` da URP e a keyword `_LIGHT_COOKIES`. Os light cookies precisam estar
ligados no asset da URP. Um sol que já tenha um cookie seu não é alterado.

## Névoa em objetos transparentes

A névoa é desenhada antes dos objetos transparentes, e cada um soma a névoa da própria distância. Pronto para usar:

- **Material:** shader `nakatimat/Fog/Transparent` (material `Fog_Transparent`), com alpha ou aditivo.
- **Partículas:** shader `nakatimat/Fog/Particle` (material `Fog_Particle`). `Lit`, `Blending` e `Torn edges` vão de faíscas a respingos.
- **Shader Graph:** coloque o sub graph `Volumetric Fog` entre a sua cor e a saída `Base Color` de um graph Unlit transparente.
- **Vidro:** `nakatimat/Fog/Glass`.

Ou acrescente no seu shader, depois do `Core.hlsl` da URP:

```hlsl
#include "Assets/_Nakatimat/CloudsFog/Shaders/FogTransparent.hlsl"

color.rgb = ApplyVolumetricFog(color.rgb, input.positionCS, input.positionWS);          // com alpha
color.rgb = ApplyVolumetricFogAdditive(color.rgb, input.positionCS, input.positionWS);  // aditivo
```

Shader transparente sem isso não recebe névoa. Se a sua cena depende da névoa desenhada por cima deles, desligue
`Before Transparents` na renderer feature Volumetric Fog.

## Névoa interativa no chão

Uma camada baixa de névoa empurrada por tudo o que passa por ela, simulada na placa de vídeo. Dê Play na cena de demonstração para ver
uma bola atravessando.

1. Coloque um componente **Interactive Fog** (nakatimat > Fog) num objeto na altura do chão. `Size` é a caixa onde a névoa vive.
2. Mexa nela: **Fog Body Disturber** num personagem (arraste os ossos; as duas mãos podem dividir uma parte) ou **Fog Disturber** num
   objeto avulso.
3. Lance uma onda por código, para um pulo ou um golpe forte:

```csharp
fog.Burst(position, radius, strength);
```

| Ajuste | O que muda |
|---|---|
| `Coverage`, `Bank Size` | quanto do chão tem névoa e a largura das manchas |
| `Density`, `Layer Height`, `Wisps` | espessura, altura e quanto ela parece rasgada |
| `Drag`, `Heap` | até onde um corpo carrega a névoa e quanto se acumula à frente |
| `Clearing`, `Refill` | quanto afina atrás de um corpo e a velocidade da volta |

Precisa da **Volumetric Fog Renderer Feature** e usa a luz e a cor do mesmo `VolumetricFogVolume`. Em área aberta, `Follow` mantém a
caixa no jogador, `Terrain` deita a névoa sobre os morros e `Mask` marca onde ela pode ficar.

## Limites

- As nuvens só são vistas de baixo.
- Luzes pontuais e spots na névoa precisam de Forward+ (ou Deferred+).
- Objetos transparentes só recebem névoa com shaders que a pedem.
- A névoa precisa de suporte a compute shader.
- Névoa interativa: uma caixa por cena, sem obstáculos na simulação (as ondas atravessam pilares) e sem efeito sobre objetos transparentes.
- Sem câmera ortográfica, sem Compatibility Mode, não testado em VR.

## Referências

Todo o código foi escrito para este projeto. Estas publicações e trabalhos guiaram:

- A. Schneider, N. Vos, *The Real-time Volumetric Cloudscapes of Horizon: Zero Dawn*, SIGGRAPH 2015 (camada de nuvens, termo powder).
- M. Wrenninge, C. Kulla, V. Lundqvist, *Oz: The Great and Volumetric*, SIGGRAPH 2013 (camadas de espalhamento múltiplo).
- S. Hillaire, *Physically Based and Unified Volumetric Rendering in Frostbite*, SIGGRAPH 2015 (integração do espalhamento).
- K. Mitchell, *Volumetric Light Scattering as a Post-Process*, GPU Gems 3, chapter 13 ([link](https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process)) (god rays em screen space).
- B. Wronski, *Volumetric Fog: Unified Compute Shader Based Solution to Atmospheric Scattering*, SIGGRAPH 2014 (névoa em células).
- L. Henyey, J. Greenstein, *Diffuse radiation in the galaxy*, 1941 (função de fase).
- S. Worley, *A Cellular Texture Basis Function*, SIGGRAPH 1996 (ruído celular).
- J. Jimenez, *Next Generation Post Processing in Call of Duty: Advanced Warfare*, SIGGRAPH 2014 (interleaved gradient noise).
- [jiaozi158/UnityVolumetricCloudsURP](https://github.com/jiaozi158/UnityVolumetricCloudsURP), inspiração para fazer nuvens no URP (nenhum código usado).

## Participe

Faça um fork, estude, quebre e melhore. Issues e pull requests são bem-vindos, inclusive de iniciantes: veja o
[CONTRIBUTING](CONTRIBUTING.md#português) para ideias por onde começar. Se ajudou você, uma estrela ajuda outros a encontrar.

## Licença

[MIT](LICENSE.md)
