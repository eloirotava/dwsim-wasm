# dwsim-wasm

O [DWSIM](https://github.com/DanWBR/dwsim11), simulador de processos de Daniel Wagner Oliveira de
Medeiros e colaboradores, compilado para WebAssembly, para rodar no navegador sem instalar nada.

Este repositório não é do projeto DWSIM nem é mantido pelo autor dele.

É a interface original (Avalonia), não uma cópia: desenhar o fluxograma, editar, resolver e salvar. O
arquivo aberto vai para um disco virtual da página, e o que o DWSIM grava sai como download.
`?abrir=arquivo.dwxmz` abre uma simulação junto com a página.

## O que muda em relação ao DWSIM instalado

- O cálculo usa um núcleo só e segura a página enquanto roda; casos pesados levam várias vezes mais tempo.
- A simulação dinâmica atualiza a tela entre os passos e pode ser parada, mas é várias vezes mais lenta.
- Não há CAPE-OPEN, extensões, nem a Biblioteca de Casos online.
- Scripts em Python (IronPython) funcionam, sem a biblioteca padrão que fica em disco.

## Como é feito

- `upstream.txt`: commit do dwsim11 usado.
- `adaptar.py`: as mudanças no código original, cada uma com a contagem de trocas conferida.
- `web/`: a página. O Avalonia não tem janelas no navegador; `Janelas.cs` faz de cada uma um `<div>`.
- `motor/`: só o cálculo, sem interface; compila nativo e em wasm.
- `aot.targets`: compila de antemão o que faz conta e desenha; o resto é interpretado.
- `testes/`: resolve os exemplos do DWSIM no Chrome e compara com o nativo; usa a interface e tira fotos.

Tudo é compilado no GitHub Actions. O site pronto é o artefato `site` do workflow `interface`; os arquivos
`.br` são para servidores que entregam conteúdo já comprimido.

Licença: GPL-3.0, a mesma do DWSIM.
