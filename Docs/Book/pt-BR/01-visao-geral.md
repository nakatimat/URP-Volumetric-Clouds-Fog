# 1. Visão geral: o que acontece num quadro

[Índice](README.md) · [Próximo](02-ruidos.md)

## A ideia

Um objeto comum é uma casca de triângulos. Nuvem e névoa não têm casca: são **volume**, ar com gotinhas dentro. Para desenhar isso,
o shader anda em pequenos passos ao longo de cada raio que sai da câmera e, em cada passo, pergunta:

1. Quanta matéria há aqui?
2. Quanta luz chega até este ponto?
3. Quanto dessa luz vem para o olho, e quanto do que está atrás ainda passa?

Isso se chama **raymarching**. A conta que junta os passos é a lei de Beer-Lambert: depois de atravessar uma distância $d$ num meio
de densidade $\sigma$, sobra

$$T = e^{-\sigma d}$$

da luz que vinha de trás. $T$ é a **transmitância** (1 = ar limpo, 0 = parede).

Todo o resto do projeto é sobre fazer isso **barato o bastante para um jogo** e **sem chiado na imagem**.

## A ordem dos desenhos

```mermaid
flowchart TD
    A[Sombra das nuvens<br/>cookie do sol] --> B[Objetos sólidos]
    B --> C[Céu]
    C --> D[Nuvens: marcha, borrão,<br/>histórico, composição]
    D --> E[Névoa: células, soma,<br/>composição, god rays]
    E --> F[Objetos transparentes<br/>cada um soma a própria névoa]
    F --> G[Pós-processamento]
```

A ordem importa:

- A sombra vem **antes** de tudo, porque o chão precisa dela para ser iluminado.
- As nuvens vêm **depois do céu** e só pintam onde a profundidade diz "aqui não há nada". Assim uma montanha esconde a nuvem com a
  borda exata, mesmo que a imagem das nuvens seja menor que a tela.
- A névoa vem **antes dos transparentes**, para cada um deles usar a névoa da própria distância (capítulo 5).

## Onde está cada coisa

| Arquivo | O que faz |
|---|---|
| `Shaders/VolumetricClouds.shader` | marcha das nuvens, borrão, histórico, sombra e composição |
| `Shaders/VolumetricFog.shader` | luz da névoa em células, composição e god rays |
| `Shaders/FogIntegrate.compute` | soma as células da frente para o fundo |
| `Shaders/FogTransparent.hlsl` | função de névoa para transparentes |
| `Shaders/DepthBlur.hlsl`, `SoftLimit.hlsl` | borrão que respeita bordas e limite de brilho |
| `Runtime/` | passes do Render Graph, volumes, clima e qualidade |
| `Editor/` | geração das texturas de ruído |
