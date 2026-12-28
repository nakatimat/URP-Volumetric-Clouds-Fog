# 4. Névoa e raios de sol

[Anterior](03-nuvens.md) · [Índice](README.md) · [Próximo](05-sombras-e-transparentes.md)

## Por que não marchar por pixel

A névoa está em todo lugar, perto e longe, e precisa de sombra e de luzes locais. Marchar por pixel da tela ficaria caro. Em vez
disso, o campo de visão é cortado numa grade de **células** (froxels, "voxels em forma de tronco de pirâmide"):

- blocos pequenos da tela (6 pixels por padrão),
- vezes **64 fatias** de profundidade, finas perto da câmera e grossas longe (Wronski, 2014):

$$z(s) = \text{near} + (\text{far} - \text{near})\, s^2$$

As 64 fatias ficam lado a lado numa textura 2D (8 × 8).

## Três etapas

**1. Espalhamento.** Para cada célula: quanta névoa há e quanta luz ela manda para a câmera.

```hlsl
float density = _FogShape.x * exp(-height * _FogShape.z);   // mais densa embaixo
// bancos de névoa que se movem: multiplica por um ruído que anda com o vento
light = ambiente + sol * sombra * cookie * fase + luzesLocais;
```

A sombra do sol vem do próprio shadow map da URP: é dela que nascem os **feixes de luz** entre pilares e árvores.

**2. Integração (compute shader).** Soma as células da frente para o fundo. Dentro de cada passo a própria névoa escurece a luz que
produz; a forma que conserva energia (Hillaire, 2015) é:

```hlsl
float stepTransmittance = exp(-scatter.a * stepLength);
light += transmittance * (1.0 - stepTransmittance) * scatter.rgb / max(scatter.a, 0.00001);
transmittance *= stepTransmittance;
_FogIntegrated[at] = float4(light, transmittance);
```

Cada fatia passa a guardar "tudo que há entre a câmera e aqui".

**3. Composição.** Cada pixel lê a grade na profundidade do que há na cena. Como a leitura é por pixel, as bordas continuam nítidas.

## Sem grão

A cada quadro a célula é amostrada num lugar diferente (profundidade pela razão áurea, posição lateral por uma sequência quasi-aleatória) e o
resultado é misturado com o do quadro anterior, reprojetado. Com o tempo cada célula "vê" muitos pontos.

## God rays

Um efeito separado, em screen space (Mitchell, GPU Gems 3): numa imagem de um quarto do tamanho, cada pixel caminha 32 amostras **em
direção ao sol na tela**, somando só o que é céu. Onde há um objeto ou uma nuvem não soma nada, e os raios aparecem sozinhos. O
resultado entra com *screen blend*, que clareia sem estourar o branco.
