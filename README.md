# Gravador Borba WhatsApp para Windows v0.1.5

Programinha de bandeja que grava ligação do WhatsApp no PC
automaticamente, tanto no aplicativo do WhatsApp quanto no
WhatsApp Web pelo navegador, como Edge e Chrome.

## Como ele sabe que tu atendeu

Enquanto está chamando, o WhatsApp só reproduz o toque.
Quando tu atende, ele abre o microfone. O programa vigia as
sessões de áudio do Windows e só grava quando tem microfone
ativo e som ativo ao mesmo tempo. Desligou, ele para sozinho
e salva o MP3.

No aplicativo, ele reconhece o processo do WhatsApp. No
navegador, quem usa microfone e som é o processo do Edge ou
do Chrome, então ele também confere se tem uma janela do
navegador com WhatsApp no título, que é a aba do WhatsApp Web
ou a janelinha da ligação.

O outro lado vem da captura da saída de som do Windows e a
tua voz vem do microfone. Os dois são misturados num MP3 só.

## Baixar pronto

Na aba Releases do repositório dá pra baixar o exe direto,
sem compilar nada.

## Gerar o exe no GitHub

1. Extrai o zip.
2. Cria um repositório novo, por exemplo
   `gravador-borba-windows`.
3. Sobe todos os arquivos, incluindo a pasta `.github`.
4. Vai em Actions, abre o Build Windows e baixa o artefato
   `GravadorBorbaWindows`.
5. Dentro vem `GravadorBorbaWhatsApp.exe`.

## Usar

1. Coloca o exe numa pasta fixa e abre ele.
2. Ele fica na bandeja, perto do relógio. Se não aparecer,
   clica na setinha de ícones ocultos.
3. Botão direito no ícone: liga "Iniciar com o Windows".
4. Faz uma ligação de teste atendendo no PC. O ícone fica
   vermelho gravando e volta verde quando desligar.
5. As gravações ficam em
   `Documentos\Gravador Borba WhatsApp`.

No menu também tem "Gravar teste manual", pra testar
microfone e som do PC sem ligação, e "Abrir pasta das
gravações".

## WhatsApp no navegador

1. Abre o WhatsApp Web no Edge ou no Chrome.
2. Deixa a aba do WhatsApp visível, ou a janelinha da
   ligação aberta, pra janela ficar com WhatsApp no título.
3. No menu do ícone, deixa ligada a opção "Gravar WhatsApp
   no navegador (Edge/Chrome)". Ela já vem ligada.

## Se não disparar

Durante uma ligação atendida no PC, clica com botão direito
no ícone e usa "Salvar diagnóstico de áudio". Ele abre um
`diagnostico.txt` mostrando as janelas do navegador e quais
processos estão com som e microfone ativos. Manda esse
arquivo e o `log.txt` da mesma pasta pra ajustar a detecção.

## Observações

- Funciona no aplicativo do WhatsApp e no WhatsApp Web pelo
  navegador.
- Se a aba do WhatsApp estiver aberta e entrar uma chamada
  de outro site no mesmo navegador, tipo Meet, pode gravar
  também. Pra evitar, desliga "Gravar WhatsApp no navegador"
  no menu.
- A captura pega o som da saída que a ligação está usando.
  Se tiver música ou vídeo tocando na mesma saída, entra na
  gravação junto.
- Com fone fica melhor. Na caixa de som, o microfone ouve o
  outro lado de novo e pode dar eco.
- Se o Windows bloquear o microfone, libera em
  Configurações > Privacidade e segurança > Microfone >
  Permitir que aplicativos da área de trabalho acessem o
  microfone.
- Gravação automática com menos de 3 segundos é descartada,
  pra não encher a pasta de disparo falso.
- Mandar áudio pra alguém não salva gravação. Ele começa
  provisório e só confirma quando ouve a voz do outro lado.
  Sem voz do outro lado, descarta no fim.
- Se o outro lado ficar mudo a ligação inteira, também
  descarta, porque pra ele parece áudio enviado.
