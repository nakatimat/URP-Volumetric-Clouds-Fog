# 3. Nuvens: marchando pelo céu

[Anterior](02-ruidos.md) · [Índice](README.md) · [Próximo](04-nevoa.md)

## Uma camada sobre uma bola

As nuvens vivem entre duas altitudes. Se a camada fosse plana, nunca encontraria o horizonte. Por isso ela é tratada como casca de uma
bola enorme (600 km de raio): longe da câmera a altitude ganha um termo $d^2 / 2R$, e as nuvens **descem até o horizonte**.

Para cada pixel de céu, o shader calcula onde o raio entra e sai da camada e divide esse trecho em passos. Raios rasantes
atravessam quilômetros, então o trecho é limitado a 8 km.

## Densidade

```hlsl
float profile = smoothstep(0.0, 0.1, height01) * smoothstep(1.0, 0.35, height01);  // base reta, topo que afina
float threshold = 1.0 - coverage * 0.75;
float density = saturate((shape * profile - threshold) / max(1.0 - threshold, 0.05) * 2.4);
```

Depois o detalhe **subtrai** das bordas. Embaixo ele é usado de um jeito (fiapos) e em cima invertido (bolhas redondas).
Acima de 0,9 de cobertura o limiar cai de propósito, para o céu poder **fechar**.

## Luz

Em cada ponto com nuvem, o shader dá mais alguns passos **na direção do sol** para saber quanta nuvem há no caminho (a profundidade
óptica $\tau$).

Só Beer-Lambert deixaria o miolo preto. Nuvem de verdade espalha a luz muitas vezes lá dentro. A aproximação (Wrenninge, 2013) soma
três versões da mesma conta, cada uma indo mais fundo e pesando menos:

$$E(\tau) = \frac{\sum_{i=0}^{2} 0{,}5^{\,i}\; e^{-\tau\, 0{,}5^{\,i}}}{1{,}75}$$

Outros temperos:

- **Powder** (Schneider): $1 - e^{-2\tau}$ escurece as bordinhas vistas de frente para o sol e dá volume.
- **Fase de Henyey-Greenstein:** a luz se espalha mais para a frente. Um lóbulo à frente e um atrás produzem a **borda prateada** quando
  o sol está atrás da nuvem.
- **Ambiente:** cor do céu em cima, cor do chão embaixo, para o lado de sombra não ficar chapado.

## Juntando os passos

```hlsl
float stepAbsorbed = 1.0 - exp(-density * Extinction * stepLength);
scattered += transmittance * stepAbsorbed * light;
transmittance *= 1.0 - stepAbsorbed;
if (transmittance < 0.01) break;   // já não se vê nada atrás: pode parar
```

A saída é a luz (`rgb`) e a transmitância (`a`). A composição usa `Blend One SrcAlpha`: **nuvem + céu × transmitância**.

## Barateando e limpando

| Técnica | O que faz |
|---|---|
| Imagem menor | marcha em meia resolução (ou um quarto) |
| Jitter | cada pixel começa num deslocamento diferente, e muda a cada quadro (Jimenez, 2014) |
| Borrão com profundidade | alisa o grão sem vazar por cima das bordas da cena |
| Histórico | 92% da imagem anterior, movida para onde a nuvem está agora |

O histórico é o que mais ajuda: ele soma, ao longo dos quadros, amostras que um quadro só não daria. O shader descobre onde aquele
pedaço de nuvem estava na tela anterior (câmera **e** vento se moveram) e **limita** a cor antiga ao intervalo dos vizinhos atuais,
para nada deixar rastro.

## Limite de brilho

`SoftLimit` comprime só o que passa de 60% do limite e escala os três canais juntos, preservando a cor. Funciona com ou sem tonemapping.

## Qualidade

| Nível | Passos | Passos de luz | Resolução mínima | Detalhe |
|---|---|---|---|---|
| Low | 12 | 2 | 1/4 | não |
| Medium | 20 | 3 | 1/2 | sim |
| High | o do Volume | o do Volume | a do Volume | sim |
