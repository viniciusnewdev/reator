# Reator

Um medidor de PC que cabe em uma linha: uso da CPU, da GPU e da memória, FPS do jogo, bateria dos aparelhos sem fio e o mudo do Discord. Fica por cima de tudo, em uma faixa de 26 pixels de altura.

![O Reator abrindo, com os números mudando, e fechando](imagens/reator.png)

O anel enche conforme o PC trabalha: azul quando está tranquilo, laranja e vermelho quando aperta. O resto só ganha cor quando algo pede atenção.

O fundo é um vidro fosco: deixa passar as cores do que está atrás e fica claro ou escuro junto com a tela, para os números continuarem fáceis de ler.

## Baixar

**[Baixar o Reator.exe](https://github.com/viniciusnewdev/reator/releases/latest/download/Reator.exe)** (Windows 10 ou 11, 64 bits)

Não tem instalador: coloque o arquivo em uma pasta sua e abra. As preferências ficam ao lado dele, em `reator.ini`.

O programa não tem assinatura digital, que é paga. Por isso o Windows pode avisar que o aplicativo não é reconhecido. Para abrir mesmo assim, clique em **Mais informações** e depois em **Executar assim mesmo**. Se preferir, leia o código e [compile você mesmo](#compilar).

## Usar

- **Abrir e fechar a faixa:** passe o mouse por cima e clique na setinha, que aparece no canto direito.
- **Clicar no que está atrás:** passe o mouse por cima. A faixa fica quase transparente e o clique atravessa. Só o canto da setinha continua clicável.
- **Mudar de lugar:** arraste pela setinha. Ele lembra a posição.
- **Fixo ou móvel:** escolha nos ajustes. No Fixo, a faixa encaixa na borda de cima do monitor, à esquerda, no centro ou à direita, e fica sempre aberta. No Móvel, ela arrasta e recolhe.
- **Escolher o que aparece:** clique nos três pontinhos, que aparecem com o mouse em cima.

![No modo Fixo, a faixa sai da borda de cima do monitor](imagens/fixo.png)

<img src="imagens/ajustes.png" width="228" alt="Ajustes: ligar e desligar cada item, escolher entre móvel e fixo e o lugar na tela, as animações e a abertura com o Windows">

## Leve

No meu PC (Ryzen 5 5600G), usa cerca de 0,1% de CPU e de 80 a 100 MB de memória. Quando um jogo ou vídeo ocupa a tela inteira, a animação cai para metade dos quadros e o vidro fica liso, sem desfoque.

Ele não acessa a internet. Para fazer o vidro, lê só o pedaço da tela atrás da faixa, que fica na memória e nunca é salvo. Com um jogo ou vídeo em tela cheia, essa leitura para. A bateria é lida só com perguntas, sem gravar nada nos aparelhos.

## O que funciona em cada PC

- **CPU, GPU e memória:** com qualquer processador ou placa que apareça no Gerenciador de Tarefas.
- **FPS:** em tela cheia, direto em placas AMD com o driver Adrenalin. Em janela, ou com outras placas, precisa abrir como administrador, e **ainda não foi testado com NVIDIA nem Intel**.
- **Mudo do Discord:** com o aplicativo do Discord para computador.
- **Bateria:** depende do aparelho. Até agora, só o teclado Aula F75 foi testado de verdade. Há suporte ainda não testado para Logitech, Razer, SteelSeries, HyperX, VXE, ATK e Bluetooth.

O que ele não consegue ler não aparece. A lista completa está em [COMPATIBILIDADE.md](COMPATIBILIDADE.md). Testou em outro aparelho? [Conte se funcionou](https://github.com/viniciusnewdev/reator/issues/new).

## Compilar

Não precisa instalar nada, porque o compilador já vem no Windows. Baixe o código e rode no PowerShell, dentro da pasta:

```powershell
powershell -ExecutionPolicy Bypass -File compilar.ps1
```

## Créditos e licença

Feito em C# com ajuda do Claude. Os protocolos de bateria vieram do [Battery Hub](https://github.com/battery-hub/battery-hub), e a ideia de aliviar durante os jogos, do [BatTray](https://github.com/MertBak/battray), como explico em [CREDITOS.md](CREDITOS.md).

Licença [MIT](LICENSE): pode usar, mudar e compartilhar.
