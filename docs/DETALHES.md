# Detalhes do WINscreenShot

Como cada recurso funciona, o que ele garante e onde estão os limites. A apresentação do app está no [README](../README.md).

## Configurações

"Configurações…", no menu da bandeja, reúne tema, atalhos, ações dos cliques, formato da cor, pasta, nome e formato dos arquivos (PNG, JPG ou WebP sem perda), o que fazer ao concluir, dados sensíveis, idiomas da leitura e tradução. Nada muda até **Salvar**.

## Teclas no overlay

| Tecla | Ação |
|---|---|
| Clique | Copia a cor do pixel, no formato escolhido nas configurações (HEX por padrão), e fecha |
| Botão direito | Seleciona a janela destacada |
| Botão do meio | Abre o histórico de cores, com todos os formatos |
| Arrastar | Seleciona uma área |
| V, A, L, R, E, P, M, T, N | Selecionar, seta, linha, retângulo, elipse, caneta, marca-texto, texto, passos (a mesma tecla desliga) |
| D, Q, B, X | Desfoque, mosaico, tarja sólida, borracha mágica (retângulo ou pincel) |
| W | Borracha: apaga inteiro cada objeto tocado, com clique ou arrasto; um arrasto se desfaz de uma vez |
| I | Conta-gotas, quando as cores estão à vista |
| O | Modo Texto: arraste sobre as palavras, duplo clique pega uma, Ctrl+A todas, Ctrl+C copia o texto |
| H | Encontra e oculta os dados sensíveis e abre a revisão |
| G | Traduz a área, ou o texto selecionado no modo Texto, e abre ou fecha o painel |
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

## Cores

- O painel do botão do meio mostra a cor sob o mouse e as 24 últimas copiadas. Clicar em um formato copia e fecha; **Ctrl+C** copia no formato padrão.
- Formatos: HEX, RGB, HSL, HSV, HCL (como `lch()`, aceito pelo CSS), CMYK, cor web (nome do CSS) e nome em português.
- CMYK é uma conversão direta, sem perfil de impressão. Cor web e nome usam a cor conhecida mais próxima, e o painel avisa quando não é exata.
- O histórico fica em `cores.json`, na pasta de dados, e pode ser apagado nas configurações, na página "Cores e cliques". Lá também dá para inverter os botões esquerdo e direito.

## Conta-gotas e borracha

- O conta-gotas aparece ao lado das cores em todas as ferramentas que têm cor, inclusive na tarja da revisão de dados sensíveis. Clique nele e depois no pixel, ou arraste dele até o pixel e solte. O scroll amplia e Esc ou o botão direito cancelam.
- Dentro da seleção, ele lê a cor como você a vê, já com as anotações. Fora dela, lê a cor da tela.
- A borracha precisa encostar no traço: o meio vazio de um retângulo sem preenchimento não conta.
- Tarjas, desfoques, mosaicos e traduções só saem com um clique direto da borracha. Passar por cima deles arrastando não os apaga, para não revelar sem querer o que está escondido.

## Ocultar informações

- **Tarja sólida** é a opção segura para senhas e chaves: nenhum pixel coberto entra na imagem.
- **Borracha mágica** também não usa os pixels cobertos. Fundo liso recebe a cor dominante da borda, degradê é interpolado e textura é reconstruída (Telea, OpenCV). Texturas fortes ficam com aparência borrada.
- **Desfoque e mosaico** são calculados a partir do original, então versões leves podem ser revertidas.

A imagem copiada, salva ou fixada é achatada e não guarda o original.

## Dados sensíveis

- **H** procura na área e oculta na hora: e-mail, telefone, CPF e CNPJ (com dígitos conferidos), CEP, endereço (rua com número, ou o campo abaixo de um rótulo "Endereço"), cartão (Luhn), chave Pix aleatória, IPv4 e IPv6, MAC, chave de produto, senhas e tokens comuns, e o nome de usuário em caminhos.
- Na revisão, o X remove uma ocultação, um clique oculta uma palavra e um arrasto oculta uma área. O painel liga e desliga categorias e troca o estilo e a cor da tarja. Esc sai da revisão e mantém tudo oculto.
- Copiar ou salvar antes do fim da busca espera ela terminar. Se ela falhar, a captura não sai sem aviso.
- A página "Dados sensíveis" das configurações guarda categorias desligadas, termos sempre ocultos e expressões regulares. Termos e expressões ficam em texto simples em `settings.json`.
- Dois motores locais leem a imagem: o do Windows mostra o primeiro resultado e o PP-OCRv5 (PaddleOCR) completa. Em 552 amostras com fundo liso, letras de 12 a 20 px e três fontes, o do Windows sozinho permitiu achar 71% dos dados, e os dois juntos, 99,8%. Telas reais podem ter resultado pior: confira antes de compartilhar. Uma senha é reconhecida pelo rótulo (`Senha`, `Password`, `API key`): ao lado dele, inclusive em outra coluna, ou logo abaixo. Sem o rótulo por perto, ou em tabelas com várias senhas sob um só título, ela pode passar.

## Ler texto

- **Ctrl+Alt+T** (alterável nas configurações): selecione uma área e o texto dela vai direto para a área de transferência.
- O reconhecimento usa o OCR do Windows (`Windows.Media.Ocr`) e roda no próprio PC. O motor fica atrás de `IOcrEngine`.
- A imagem é ampliada até 2,5 vezes antes da leitura. Com letras de 12 px isso baixou o erro de 18% para 5% nos testes.
- Áreas ocultadas são lidas já ocultas.
- Limites do motor: às vezes ele junta palavras vizinhas e troca caracteres parecidos (`l` e `1`, `U` e `lJ`), mais em fontes de código.
- Idiomas ausentes podem ser instalados na página "Leitura de texto" das configurações. Quem baixa é o Windows Update.

## Traduzir

- **Ctrl+Alt+G** seleciona uma área e já traduz; com a captura aberta, **G** faz o mesmo. A tradução aparece sobre a imagem e no painel ao lado, com o original. Ctrl+Z tira a tradução da imagem.
- O texto é traduzido por parágrafos. Na imagem, o original é apagado pela borracha mágica e a letra diminui se a tradução não couber.
- Títulos e textos sobre fotos passam por uma segunda leitura local, mais lenta. A tradução mantém a cor, o negrito e as maiúsculas, e ganha um contorno para continuar legível. Letras muito decoradas ainda podem ser lidas errado.
- **Corrigir a leitura:** clique em um trecho do **Original**, no painel, e digite. **Enter** ou **Traduzir correções** traduz só o que mudou. Um campo vazio deixa aquele trecho como está na imagem. As correções valem para a captura aberta.
- **DeepL** (padrão): precisa de uma chave de API sua; a janela de configuração da tradução mostra o passo a passo. O plano gratuito (Developer) dá 1 milhão de caracteres no total, e os termos dele não permitem enviar dados pessoais. **Ollama** (opcional): usa um modelo instalado por você, no seu PC ou em outro servidor compatível.
- Só o texto é enviado, nunca a imagem. Antes do primeiro envio para cada destino fora deste PC, o app mostra o texto e pede permissão. Isso inclui servidores na rede e modelos de nuvem do Ollama.
- O que estiver ocultado não é lido nem enviado. Para não enviar um dado, oculte-o antes de traduzir.
- A chave fica em `settings.json`, criptografada com DPAPI: só a sua conta do Windows neste PC consegue ler.
- Copiar ou salvar durante a tradução espera ela terminar. Se ela falhar, a captura continua aberta.
- O idioma de origem depende do que o OCR do Windows consegue ler: japonês ou russo, por exemplo, exigem o idioma instalado no Windows.

## Dados locais

Configurações e log técnico ficam em `%APPDATA%\WINscreenShot`, ou na pasta `Dados` da versão portátil. O log guarda tempos e tipos de erro, nunca o conteúdo da tela nem o texto lido. A variável `WINSCREENSHOT_DATA` troca essa pasta. O app só acessa a rede para traduzir ou testar o tradutor, quando você pede.

O ONNX Runtime oficial registra eventos de uso no Windows (ETW). O app desliga esses eventos, mas a documentação dele avisa que um evento mínimo de inicialização pode ser registrado antes disso. Pelo código do app, nenhuma imagem ou texto é enviado.
