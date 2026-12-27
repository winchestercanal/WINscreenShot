# WINsnap

Captura de tela para Windows 11 com edição no local. O nome do produto fica em `src/WINsnap.Core/AppInfo.cs`.

**Estado:** Fase 5 de 7 (captura, barra no local, anotações, fixar na tela, copiar a cor de um pixel, desfoque, mosaico, tarja, borracha mágica, zoom, leitura de texto e ocultação automática de dados sensíveis).

## Compilar, testar e executar

Requer Windows 11 e o SDK do .NET 10.

```powershell
dotnet build WINsnap.sln -c Release
dotnet run --project tests/WINsnap.Tests
.\src\WINsnap.App\bin\Release\net10.0-windows10.0.26100.0\WINsnap.exe
```

`RealScreenTests` captura os monitores reais para comparar os dois métodos de captura; nenhuma imagem é gravada.

## Teclas no overlay

| Tecla | Ação |
|---|---|
| Clique | Copia o código hex da cor do pixel e fecha |
| Arrastar | Seleciona uma área |
| Ctrl+clique | Seleciona a janela destacada |
| V, A, L, R, E, P, M, T, N | Selecionar, seta, linha, retângulo, elipse, caneta, marca-texto, texto, passos (a mesma tecla desliga) |
| D, Q, B, X | Desfoque, mosaico, tarja sólida, borracha mágica (retângulo ou pincel) |
| O | Modo Texto: arraste sobre as palavras, duplo clique pega uma, Ctrl+A todas, Ctrl+C copia o texto |
| H | Encontra e oculta os dados sensíveis e abre a revisão |
| Scroll do mouse | Amplia a área em até 1600% (botão do meio arrasta a imagem) |
| Shift ao desenhar | Quadrado, círculo ou linha em ângulos de 45° |
| Shift no marca-texto | Traço livre (sem Shift ele é reto) |
| Duplo clique em um texto | Edita o texto (Esc ou Ctrl+Enter conclui) |
| Delete | Exclui o objeto selecionado |
| Ctrl+Z / Ctrl+Y | Desfaz / refaz, sem limite |
| Setas | Move o objeto selecionado ou a seleção em 1 px (com Ctrl, 10 px) |
| Shift + setas | Redimensiona pela borda direita ou inferior |
| Ctrl+C | Copia e fecha |
| Ctrl+S | Salva na pasta padrão e fecha |
| Ctrl+P | Fixa na tela (duplo clique ou Esc fecha a janela fixada) |
| F12 | Salvar como |
| Esc | Sai do texto, da ferramenta, do objeto e do zoom; depois fecha |

## Ocultar informações

- **Tarja sólida** é a opção segura para senhas e chaves: nenhum pixel coberto entra na imagem.
- **Borracha mágica** também não usa os pixels cobertos. Fundo liso recebe a cor dominante da borda, degradê é interpolado e textura é reconstruída (Telea, OpenCV). Texturas fortes ficam com aparência borrada.
- **Desfoque e mosaico** são calculados a partir do original, então versões leves podem ser revertidas.

A imagem copiada, salva ou fixada é achatada e não guarda o original.

## Dados sensíveis

- **H** procura na área e oculta na hora: e-mail, telefone, CPF e CNPJ (com dígitos conferidos), CEP, endereço (rua com número, ou o campo abaixo de um rótulo "Endereço"), cartão (Luhn), chave Pix aleatória, IPv4 e IPv6, MAC, chave de produto, senhas e tokens comuns, e o nome de usuário em caminhos.
- Na revisão, o X remove uma ocultação, um clique oculta uma palavra e um arrasto oculta uma área. O painel liga e desliga categorias e troca o estilo e a cor da tarja. Esc sai da revisão e mantém tudo oculto.
- Copiar ou salvar antes do fim da busca espera ela terminar. Se ela falhar, a captura não sai sem aviso.
- "Dados sensíveis…", no menu da bandeja, guarda categorias desligadas, termos sempre ocultos e expressões regulares. Termos e expressões ficam em texto simples em `settings.json`.
- Dois motores locais leem a imagem: o do Windows mostra o primeiro resultado e o PP-OCRv5 (PaddleOCR) completa. Em 552 amostras com fundo liso, letras de 12 a 20 px e três fontes, o do Windows sozinho permitiu achar 71% dos dados, e os dois juntos, 99,8%. Telas reais podem ter resultado pior: confira antes de compartilhar.

## Ler texto

- **Ctrl+Alt+T** (alterável no menu da bandeja): selecione uma área e o texto dela vai direto para a área de transferência.
- O reconhecimento usa o OCR do Windows (`Windows.Media.Ocr`) e roda no próprio PC. O motor fica atrás de `IOcrEngine`.
- A imagem é ampliada até 2,5 vezes antes da leitura. Com letras de 12 px isso baixou o erro de 18% para 5% nos testes.
- Áreas ocultadas são lidas já ocultas.
- Limites do motor: às vezes ele junta palavras vizinhas e troca caracteres parecidos (`l` e `1`, `U` e `lJ`), mais em fontes de código.
- Idiomas ausentes podem ser instalados em "Idiomas do reconhecimento de texto", no menu da bandeja. Quem baixa é o Windows Update.

## Estrutura

- `WINsnap.Core`: geometria, sessão do overlay, anotações, imagem, configurações. Sem interface gráfica.
- `WINsnap.Capture`: Windows.Graphics.Capture, GDI de reserva, HDR, monitores e janelas.
- `WINsnap.Imaging`: desenho das anotações, efeitos de ocultação, codificação dos arquivos e da área de transferência.
- `WINsnap.Ocr`: leitura de texto com o motor do Windows e com o PP-OCRv5.
- `WINsnap.App`: bandeja, atalho, overlay, barra, janela fixada e textos (`Resources/Texts.resx`).

## Dados locais

Configurações e log técnico ficam em `%APPDATA%\WINsnap`. O log guarda tempos e tipos de erro, nunca o conteúdo da tela nem o texto lido. A variável `WINSNAP_DATA` troca essa pasta. O app não acessa a rede.

O ONNX Runtime oficial registra eventos de uso no Windows (ETW). O app desliga esses eventos, mas a documentação dele avisa que um evento mínimo de inicialização pode ser registrado antes disso. Pelo código do app, nenhuma imagem ou texto é enviado.

## Dependências

| Pacote | Licença | Uso |
|---|---|---|
| Vortice.Direct3D11 | MIT | Ler os quadros capturados |
| CommunityToolkit.Mvvm | MIT | MVVM |
| OpenCvSharp4 e runtime.win.slim | Apache-2.0 | Desfoque e borracha mágica |
| RapidOcrNet, com os modelos PP-OCRv5 | Apache-2.0 | Segunda leitura na busca de dados sensíveis |
| Microsoft.ML.OnnxRuntime | MIT | Executar os modelos (eventos de uso desligados) |
| SkiaSharp | MIT | Usado pelo RapidOcrNet |
| Clipper2 | BSL-1.0 | Usado pelo RapidOcrNet |
| xunit.v3 | Apache-2.0 | Somente testes |
