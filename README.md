<div align="center">

<img src="docs/imagens/icone.png" width="96" alt="Ícone do WINscreenShot">

# WINscreenShot

**Capture, anote, esconda dados pessoais, copie textos e traduza, tudo na própria tela.**

Um app de captura de tela gratuito, nativo e em português para Windows 11.

[![Windows 11](https://img.shields.io/badge/Windows-11-0078D4)](#requisitos)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](#compilar)
[![Licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-2ea44f)](LICENSE)
[![Canal WINchester](https://img.shields.io/badge/YouTube-Canal%20WINchester-FF0000)](https://www.youtube.com/@winchestercanal)

[**Baixar**](https://github.com/winchestercanal/WINscreenShot/releases) · [Recursos](#recursos) · [Atalhos](#atalhos) · [Privacidade](#privacidade) · [Detalhes](docs/DETALHES.md)

<img src="docs/imagens/anotacoes.png" width="900" alt="Captura com seta, retângulo, passos numerados, desfoque e a barra de ferramentas">

</div>

## Por que usar

Aperte o atalho, selecione e pressione **Ctrl+C**. O caminho comum é só esse. O resto fica a um clique, na barra que aparece ao lado da seleção, sem abrir um editor à parte.

- **Rápido:** nos testes, a tela de captura abriu em 136 ms (mediana de 50 capturas no PC de desenvolvimento).
- **Privado:** captura, leitura de texto e detecção de dados rodam no seu PC. Sem conta e sem telemetria própria.
- **Leve em repouso:** fica na bandeja sem consumo de CPU mensurável enquanto espera.

## Recursos

### ✏️ Anote sem sair da tela

Seta, linha, retângulo, elipse, caneta, marca-texto, texto e passos numerados. Tudo pode ser movido, editado e desfeito sem limite. Use o scroll para ampliar em até 1600% e **Ctrl+P** para fixar a captura na tela.

O **conta-gotas**, ao lado das cores, pega a cor exata de um pixel: clique nele e depois no pixel, ou arraste até lá, com uma lupa para acertar. A **borracha** apaga inteiro cada objeto que ela tocar.

### 🛡️ Esconda dados pessoais com uma tecla

Pressione **H** e o app procura e-mail, telefone, CPF, CNPJ, CEP, endereço, cartão, chave Pix, IP, senhas e tokens. Você revisa antes de copiar.

<div align="center"><img src="docs/imagens/dados-sensiveis.png" width="820" alt="E-mail, telefone, CPF, cartão e senha cobertos por tarjas automaticamente"></div>

Também há desfoque, mosaico, tarja sólida e uma borracha mágica, que apaga o conteúdo e reconstrói o fundo. A imagem final é achatada: o que a tarja cobriu não vai junto no arquivo.

> A detecção ajuda, mas não é infalível. Confira a imagem antes de compartilhar.

### 🎨 Copie qualquer cor

Clique em um pixel e a cor vai para a área de transferência. O **botão do meio** abre o histórico, com cada cor em HEX, RGB, HSL, HSV, HCL, CMYK, cor web e nome em português.

<div align="center"><img src="docs/imagens/cores.png" width="620" alt="Histórico de cores com os oito formatos"></div>

### 🔤 Copie o texto de imagens

Com **Ctrl+Alt+T**, selecione uma área e o texto dela é copiado. Serve para vídeos, fotos e janelas que não deixam selecionar.

### 🌐 Traduza sobre a imagem

Com **Ctrl+Alt+G**, a tradução aparece no lugar do texto original e em um painel ao lado, onde você corrige a leitura se precisar. Funciona com o DeepL, usando a sua chave de API, ou com um modelo local no Ollama.

| Original | Traduzido |
|:---:|:---:|
| <img src="docs/imagens/traducao-antes.jpg" width="440" alt="Imagem com um título em inglês"> | <img src="docs/imagens/traducao-depois.jpg" width="440" alt="A mesma imagem com o título traduzido para o português"> |

Logotipos e letras decoradas podem ser lidos ou traduzidos por engano, como o "intel" deste exemplo. No painel, dá para corrigir o trecho ou deixá-lo como no original.

### ⚙️ Do seu jeito

Tema claro ou escuro, atalhos, ação de cada botão do mouse, formato padrão da cor, pasta, nome dos arquivos e formato PNG, JPG ou WebP.

## Baixar

Na página de [**Releases**](https://github.com/winchestercanal/WINscreenShot/releases):

| Arquivo | Para quem |
|---|---|
| `WINscreenShot-…-instalador.exe` | Quer instalar normalmente. Não pede administrador. |
| `WINscreenShot-…-portatil.zip` | Quer só extrair e usar. Tudo fica na pasta do programa. |

Os dois já incluem o .NET. Como ainda não há assinatura digital, o Windows pode mostrar o aviso "O Windows protegeu o computador". Baixe somente por esta página.

### Requisitos

Windows 11 de 64 bits. A tradução precisa de uma chave do DeepL ou do Ollama; o resto funciona sem internet.

## Atalhos

| Ação | Atalho |
|---|---|
| Selecionar uma área | Arrastar |
| Copiar a cor | Clique |
| Capturar a janela destacada | Botão direito |
| Histórico de cores | Botão do meio |
| Copiar / salvar / salvar como | **Ctrl+C** / **Ctrl+S** / **F12** |
| Fixar na tela | **Ctrl+P** |
| Esconder dados sensíveis | **H** |
| Selecionar texto da imagem | **O** |
| Traduzir | **G** |
| Conta-gotas | **I** |
| Borracha de objetos | **W** |
| Desfazer / refazer | **Ctrl+Z** / **Ctrl+Y** |
| Sair | **Esc** |

A lista completa está em [Detalhes](docs/DETALHES.md#teclas-no-overlay). Os atalhos que abrem a captura podem ser trocados nas configurações.

## Privacidade

- A imagem **nunca** sai do seu PC pelo app.
- Só a tradução usa a rede, e envia apenas o texto. Antes do primeiro envio, o app mostra o que será enviado e pede permissão.
- O que você escondeu não é lido nem enviado.
- A chave do DeepL é guardada com a criptografia do Windows (DPAPI).
- O registro técnico não guarda o texto lido nem os dados encontrados.

Os pormenores, inclusive o comportamento do ONNX Runtime, estão em [Dados locais](docs/DETALHES.md#dados-locais).

## Compilar

Requer Windows 11 e o SDK do .NET 10.

```powershell
git clone https://github.com/winchestercanal/WINscreenShot.git
cd WINscreenShot
dotnet build WINscreenShot.sln -c Release
dotnet run --project tests/WINscreenShot.Tests
.\src\WINscreenShot.App\bin\Release\net10.0-windows10.0.26100.0\WINscreenShot.exe
```

`RealScreenTests` captura os monitores reais para comparar os dois métodos de captura; nenhuma imagem é gravada.

<details>
<summary><b>Gerar o instalador e a versão portátil</b></summary>

```powershell
pwsh publicar\publicar.ps1
```

Os arquivos saem em `artifacts`. O instalador exige o [Inno Setup 6](https://jrsoftware.org/isinfo.php); sem ele, só a versão portátil é gerada. Desinstalar mantém as configurações em `%APPDATA%\WINscreenShot`.

</details>

<details>
<summary><b>Estrutura do projeto</b></summary>

- `WINscreenShot.Core`: geometria, sessão do overlay, anotações, imagem, configurações. Sem interface gráfica.
- `WINscreenShot.Capture`: Windows.Graphics.Capture, GDI de reserva, HDR, monitores e janelas.
- `WINscreenShot.Imaging`: desenho das anotações, efeitos de ocultação, codificação dos arquivos e da área de transferência.
- `WINscreenShot.Ocr`: leitura de texto com o motor do Windows e com o PP-OCRv5.
- `WINscreenShot.Translation`: DeepL, Ollama e a criptografia da chave, atrás de `ITranslator`.
- `WINscreenShot.App`: bandeja, atalho, overlay, barra, janela fixada, configurações e textos (`Resources/Texts.resx`).
- `publicar`: versão portátil, instalador e a lista de licenças que acompanha os dois.

</details>

## Dependências

| Pacote | Licença | Uso |
|---|---|---|
| Vortice.Direct3D11 | MIT | Ler os quadros capturados |
| CommunityToolkit.Mvvm | MIT | MVVM |
| OpenCvSharp4 e runtime.win.slim | Apache-2.0 | Desfoque, borracha mágica e arquivos WebP |
| RapidOcrNet, com os modelos PP-OCRv5 | Apache-2.0 | Segunda leitura na busca de dados sensíveis |
| Microsoft.ML.OnnxRuntime | MIT | Executar os modelos (eventos de uso desligados) |
| SkiaSharp | MIT | Usado pelo RapidOcrNet |
| Clipper2 | BSL-1.0 | Usado pelo RapidOcrNet |
| .NET e WPF | MIT | Incluídos no pacote publicado |
| Microsoft.Windows.SDK.NET.Ref | Termos do Windows SDK | Acesso às APIs do Windows, incluído no pacote |
| Inno Setup | Licença própria, gratuita | Somente gerar o instalador |
| xunit.v3 | Apache-2.0 | Somente testes |

A lista completa, com os textos das licenças, acompanha o app no arquivo `LICENCAS.txt`.

## Contribuir

Encontrou um problema ou tem uma ideia? Abra uma [issue](https://github.com/winchestercanal/WINscreenShot/issues) e conte a versão do Windows, o que você fez e o que aconteceu. Antes de anexar uma captura, confira se ela não mostra dados pessoais.

## Autor e licença

Criado pelo **[Canal WINchester](https://www.youtube.com/@winchestercanal)**. Se a ferramenta ajudou você, inscreva-se no canal.

Distribuído sob a [licença MIT](LICENSE): você pode usar, modificar e redistribuir, desde que mantenha o aviso de autoria. As dependências têm licenças próprias, listadas acima.
