# 2. Os ruídos que dão forma às nuvens

[Anterior](01-visao-geral.md) · [Índice](README.md) · [Próximo](03-nuvens.md)

## Por que assar o ruído

Calcular ruído 3D custa caro, e a marcha pergunta a densidade milhões de vezes por quadro. Então o ruído é calculado **uma vez**, no
editor, e guardado em texturas 3D que se repetem nas três direções. No jogo, o shader só lê.

## Dois ingredientes

- **Value noise em várias escalas (fBm):** manchas macias. Dá o "corpo".
- **Ruído celular (Worley, 1996):** a distância até o ponto aleatório mais próximo. Invertido, vira bolhas redondas, o
  "couve-flor" das nuvens.

A forma principal (`CloudsShape3D`, 128³) é o fBm com o piso levantado pelas células, a chamada **Perlin-Worley** de Schneider (2015):

```csharp
float billows = Fbm(p, 4, 4);
float cells = (1f - Worley(p, 4)) * 0.625f + (1f - Worley(p, 8)) * 0.25f + (1f - Worley(p, 16)) * 0.125f;
return Mathf.InverseLerp(cells - 1f, 1f, billows);
```

O detalhe (`CloudsDetail3D`, 32³) é só celular, pequeno, e serve para **roer as bordas**. A névoa usa uma textura própria,
`CloudsNoise3D` (64³).

## O truque da equalização

Ruído somado costuma se amontoar no meio: quase tudo vale perto de 0,5. Com isso, um controle de "cobertura do céu" não faz nada em
boa parte do curso e depois muda tudo de repente.

A solução é **equalizar**: ordenar todos os valores e substituir cada um pela sua posição na fila. Depois disso, cada valor de 0 a 1
é igualmente comum, e "cobertura" passa a significar **fatia do céu**.

```csharp
System.Array.Sort(sorted, order);
for (int rank = 0; rank < order.Length; rank++)
{
    bytes[order[rank]] = (byte)(rank * 256L / order.Length);
}
```

## Níveis menores (mip)

A textura guarda versões reduzidas. Longe, o shader lê uma versão menor: sem isso o horizonte "faísca", porque um passo da marcha
pula vários detalhes de uma vez.
