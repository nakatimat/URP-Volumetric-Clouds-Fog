# URP Volumetric Clouds & Fog

Nuvens e névoa volumétricas com raymarching para **Unity 6 (6000.3) + URP 17.3**, em Render Graph.

[English](README.md)

![Nuvens e névoa com sol baixo](Docs/Images/colonnade.png)

![Luz dentro das colunas](Docs/Images/interior.png)

## O que tem

**Nuvens**
- Uma camada entre duas altitudes, iluminada pela luz principal e pela ambiente, então acompanha a hora do dia.
- Climas (Clear, Fair, Cloudy, Overcast, Storm) com transição suave por código.
- Aproximação de espalhamento múltiplo, borda prateada, vento e níveis de qualidade.

**Névoa**
- Feixes de luz feitos pelas sombras da luz principal.
- Luzes pontuais e spots brilham na névoa (Forward+).
- Queda por altura, bancos de névoa que se movem e filtro que respeita a profundidade.
- God rays opcionais em screen space, que somem atrás de objetos e nuvens.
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

## Limites

- As nuvens só são vistas de baixo e não fazem sombra no chão.
- Os feixes da névoa precisam de shadow maps: com Screen Space Shadows ligado não há feixes.
- Luzes pontuais e spots na névoa precisam de Forward+ (ou Deferred+).
- Objetos transparentes recebem a névoa do que está atrás deles.
- Sem câmera ortográfica, sem Compatibility Mode, não testado em VR.

## Referências

Todo o código foi escrito para este projeto. Estas publicações e trabalhos guiaram:

- A. Schneider, N. Vos, *The Real-time Volumetric Cloudscapes of Horizon: Zero Dawn*, SIGGRAPH 2015 (camada de nuvens, termo powder).
- M. Wrenninge, C. Kulla, V. Lundqvist, *Oz: The Great and Volumetric*, SIGGRAPH 2013 (camadas de espalhamento múltiplo).
- S. Hillaire, *Physically Based and Unified Volumetric Rendering in Frostbite*, SIGGRAPH 2015 (integração do espalhamento).
- K. Mitchell, *Volumetric Light Scattering as a Post-Process*, GPU Gems 3, chapter 13 ([link](https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process)) (god rays em screen space).
- L. Henyey, J. Greenstein, *Diffuse radiation in the galaxy*, 1941 (função de fase).
- S. Worley, *A Cellular Texture Basis Function*, SIGGRAPH 1996 (ruído celular).
- J. Jimenez, *Next Generation Post Processing in Call of Duty: Advanced Warfare*, SIGGRAPH 2014 (interleaved gradient noise).
- [jiaozi158/UnityVolumetricCloudsURP](https://github.com/jiaozi158/UnityVolumetricCloudsURP), inspiração para fazer nuvens no URP (nenhum código usado).

## Licença

[MIT](LICENSE.md)
