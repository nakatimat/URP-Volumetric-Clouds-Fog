# 6. Problemas que apareceram e como foram resolvidos

[Anterior](05-sombras-e-transparentes.md) · [Índice](README.md)

Esta é a parte que um artigo técnico costuma pular.

## Nuvens pouco redondas e granuladas
**Causa:** um ruído só, e cada quadro começava do zero.
**Correção:** ruídos separados para forma e detalhe (Perlin-Worley equalizado), curvatura no horizonte e acumulação entre quadros.

## Névoa cara para somar
**Causa:** somar as fatias num pixel shader obriga cada célula a recomeçar da câmera.
**Correção:** um compute shader percorre cada coluna **uma vez**.

## A sombra das nuvens existia, mas não se via
Numa ilha de 400 m, medindo a textura só na área jogável, todos os pontos valiam **1,00** (sol pleno).
**Causa:** nuvens de 3 km são maiores que o mapa inteiro.
**Correção:** um tamanho próprio para as manchas (`Shadow Size`), ou nuvens do céu menores.
**Lição:** olhar o número **onde o jogador está**, não a média da textura toda.

## A sombra aparecia muito fraca
**Causa:** ela só tira a luz direta do sol, e com o sol baixo boa parte da claridade vem do céu.
**Correção:** miolo da sombra mais escuro do que o interior da própria nuvem. É uma escolha artística, não física.

## Manchas pequenas correndo depressa demais
**Causa:** manchas encolhidas 15 vezes, andando na mesma velocidade do vento.
**Correção:** não encolher o vento junto, para a velocidade diminuir na mesma proporção.
**Troca:** com manchas de tamanho próprio, elas deixam de ser a sombra daquela nuvem que você vê. Com `Shadow Size` 0 voltam a ser.

## Nuvens menores escureceram o mapa inteiro
Para sombra e céu combinarem, as nuvens foram reduzidas de 3 km para 800 m, e a área passou a ficar **84% do tempo na sombra**.
**Causa:** com o sol a 19°, cada raio atravessa muitas nuvens pequenas na diagonal.
**Correção:** camada mais fina (300 m em vez de 900 m): cerca de 49% de sombra.

## "Screen Space Shadows apaga os feixes"
Isso estava escrito como limitação. Ao investigar, não se confirmou: a URP troca a forma de ler sombras só enquanto desenha os sólidos e
**restaura antes** de a névoa ser desenhada, e os feixes mediram igual com a opção ligada e desligada. A frase saiu do README.
**Lição:** limitação também precisa de teste.

## Quanto custa a sombra
Entre **0,1 e 0,2 ms** por quadro em 1920×1080, numa RTX 3060, medido no editor alternando com e sem, 150 quadros cada.

## O que ainda falta
- Nuvens vistas de dentro ou de cima.
- Câmera ortográfica, Compatibility Mode e VR.
