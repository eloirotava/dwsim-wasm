# dwsim-wasm

O [DWSIM](https://github.com/DanWBR/dwsim11), simulador de processos de Daniel Wagner Oliveira de
Medeiros e colaboradores, compilado para WebAssembly, para rodar no navegador sem instalar nada.

Em construção. Este repositório não é do projeto DWSIM nem é mantido pelo autor dele.

- `upstream.txt`: commit do dwsim11 usado.
- `adaptar.py`: as mudanças feitas no código original (threads, caminhos de arquivo).
- `motor/`: abre um fluxograma, resolve e devolve as correntes; compila nativo e em wasm.
- `testes/`: roda os exemplos do DWSIM no Chrome e compara com o resultado nativo.

Licença: GPL-3.0, a mesma do DWSIM.
