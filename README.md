# dwsim-wasm

O [DWSIM](https://github.com/DanWBR/dwsim11), simulador de processos de Daniel Wagner Oliveira de
Medeiros e colaboradores, compilado para WebAssembly, para rodar no navegador sem instalar nada.

Este repositório não é do projeto DWSIM nem é mantido pelo autor dele.

É a interface original (Avalonia), não uma cópia: desenhar o fluxograma, editar, resolver e salvar. O
arquivo aberto vai para um disco virtual da página. No Chrome e no Edge, salvar grava no próprio arquivo do
computador; nos outros navegadores, sai como download. `?abrir=arquivo.dwxmz` abre uma simulação junto com a página.

## O que muda em relação ao DWSIM instalado

- O cálculo usa um núcleo só; casos pesados levam várias vezes mais tempo. Coluna, reator, reciclo e fluxograma
  grande são resolvidos numa segunda cópia do motor, fora da página, com andamento e botão Parar. Casos leves,
  sensibilidade e otimizador rodam na própria página; o otimizador a segura até terminar.
- O trabalho não salvo tem cópia de segurança no navegador (IndexedDB), a cada minuto e ao esconder a aba. Fechar
  com mudanças pede confirmação, e na abertura seguinte o DWSIM oferece a recuperação.
- A simulação dinâmica atualiza a tela entre os passos e pode ser parada; leva de 1,5 a 6 vezes o tempo do nativo.
- Na planilha, digitar em cima da célula já começa a edição (o original pede F2 ou duplo clique).
- Não há CAPE-OPEN, extensões, nem a Biblioteca de Casos online.
- Scripts em Python (IronPython) funcionam, sem a biblioteca padrão que fica em disco.

## Casos de aula

`exercicios.html` lista os casos da pasta `exemplos/`, com o roteiro escrito dentro de cada fluxograma:

- `SeparacaoEmEstagios.dwxmz`: três estágios com recompressão; a pressão do 2º estágio que dá mais óleo fica
  perto de 11,5 bar. O caso do otimizador já vem montado.
- `ControleDeNivel.dwxmz`: separador com controle de nível e de pressão, e a carga subindo 30% aos 5 minutos.
  Ligue o relógio de "Solver Dinâmico" (o DWSIM não guarda isso no arquivo), vá em "Controles do Integrador" e
  aperte ▶.
- `ValvulaDeAlivio.dwxmz`: orifício de PSV pela API RP 520.
- `HidratoEmLinhaDeGas.dwxmz`: use o modelo Chen-Guo; os outros três do DWSIM dão pressões de formação muito baixas
  para gás natural.

Os casos são gerados por `motor/nativo/Casos.cs` e `Exemplo.cs`.

## Como é feito

- `upstream.txt`: commit do dwsim11 usado.
- `adaptar.py`: as mudanças no código original, cada uma com a contagem de trocas conferida.
- `web/`: a página. O Avalonia não tem janelas no navegador; `Janelas.cs` faz de cada uma um `<div>`.
- `comum/Fora.cs`: leva o fluxograma para a cópia do motor e traz os resultados; conferido nos exemplos do DWSIM.
- `motor/`: só o cálculo, sem interface; compila nativo e em wasm.
- `aot.targets`: compila de antemão o que faz conta e desenha; o resto é interpretado.
- `testes/`: resolve os exemplos do DWSIM no Chrome e compara com o nativo; usa a interface e tira fotos.

Tudo é compilado no GitHub Actions. O site pronto é o artefato `site` do workflow `interface`; os arquivos
`.br` são para servidores que entregam conteúdo já comprimido. A pasta `f-NÚMERO` muda a cada compilação e pode ser
servida com `Cache-Control: immutable`; o resto deve ser revalidado.

Licença: GPL-3.0, a mesma do DWSIM.
