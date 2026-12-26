# O que funciona em cada PC

**CPU, GPU e memória:** Windows 10 ou 11 de 64 bits, com qualquer processador ou placa de vídeo que apareça no Gerenciador de Tarefas.

**FPS do jogo:**

- **Placa AMD com o driver Adrenalin:** funciona sem permissão nenhuma. Testado com uma RX 7600.
- **Jogo em janela, NVIDIA, Intel e outras:** usa o contador de quadros do Windows. O Reator precisa ser aberto como administrador, ou o usuário precisa estar no grupo "Usuários de log de desempenho". O contador foi testado em um PC com AMD e bateu com o número do driver, mas ainda não foi testado com NVIDIA nem Intel. Em janela, o número leva de 5 a 10 segundos para aparecer. Jogos feitos com tecnologia de site (WebView2) também contam, testado com um; os feitos em Electron, não.

**Mudo do Discord:** aplicativo do Discord para computador.

**Bateria:** depende do aparelho, porque cada marca usa um protocolo próprio. Se o Reator não consegue ler, o item não aparece. Ele nunca inventa um número.

| Aparelho | Ligação | Situação |
|---|---|---|
| Aula F75 | receptor USB | **testado** |
| Outros teclados com o mesmo receptor (Aula F87 Pro e F99 Pro, MCHOSE K87 e G98 Pro) | receptor USB | não testado |
| Mouses VXE e ATK | receptor USB | não testado |
| Mouses e teclados Logitech com HID++ 2.0 | receptor USB | não testado |
| Mouses e teclados Razer sem fio | receptor USB | não testado |
| SteelSeries Arctis 7+, Nova 3P, 5, 7 e Nova Pro Wireless | receptor USB | não testado |
| HyperX Cloud II, III, III S e Stinger 2 sem fio | receptor USB | não testado |
| Teclado, mouse ou fone de qualquer marca | Bluetooth, se o Windows mostrar a bateria dele | não testado |

"Não testado" quer dizer que o protocolo foi implementado a partir de projetos abertos, mas ninguém confirmou no Reator com o aparelho na mão.

**Não funciona:** fones cujo receptor não envia a bateria, como o Havit Fuxi-H3 pelo receptor USB.

O Reator só faz perguntas de leitura. Não grava nada nos aparelhos, e marcas fora da lista não recebem nenhum comando.
