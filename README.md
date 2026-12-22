# Clara Studio

Programa de código aberto para os **vídeos e artes da Pascom**, feito pela Pascom da Paróquia São José Operário
(Ilha do Governador, RJ). É o quinto programa da série [MiguelAngelus](https://github.com/dobylucky78-droid/miguelangelus).

- **✂ Cortes:** versão em pé de qualquer vídeo (seguindo o rosto), transcrição no próprio computador, sugestões de trechos, legenda, música e vinhetas — o mesmo motor do [MiguelAngelus Cast](https://github.com/dobylucky78-droid/miguelangelus-cast).
- **🎞 Edição:** editor de vídeo simples, com faixas, textos e transições.
- **🖼 Imagens:** artes para posts, stories e cartazes.
- **🎬 Animação:** bonequinhos, cenários, 2-D e 3-D.

## Baixar

O programa pronto (assinado) fica em **Releases**: baixe o **`Instalar-Clara-Studio.exe`** e instale. A partir da 1.0.0
o Clara Studio avisa quando sai versão nova e se atualiza sozinho, quando você mandar (só com instalador assinado).

O instalador traz **só o programa** (~53 MB). O resto vem em **📦 Componentes**, quando você quiser ou na primeira vez que precisar:
FFmpeg, detector de rostos, o instalador do Python (uv), o **Miguel** (2-D e 3-D) e os cenários. Os pacotes ficam na versão
**componentes** deste repositório e cada um é conferido (tamanho e SHA-256 gravados no programa) antes de ser instalado.

## Compilar

Precisa do .NET 8 SDK e do **FFmpeg LGPL** (nunca a GPL: o Studio é MIT), como no Cast.

```
dotnet publish -c Release -o ..\saida
```

## Dados e privacidade

- Projetos, ajustes, vozes e personagens ficam no computador (`%LOCALAPPDATA%`). Nada sai do computador sem a pessoa pedir.
- As vozes e os personagens da paróquia **não** estão neste repositório nem nos componentes: são de pessoas reais, usados com autorização por escrito. O único personagem público é o **Miguel**, autor da série MiguelAngelus.
- Menores aparecem só em caricatura.

## Licença

MIT — veja `LICENSE`. Componentes de terceiros mantêm as suas licenças (FFmpeg: LGPL 2.1, roda como programa separado; WebView2: Microsoft).
