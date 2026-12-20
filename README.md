# XIV Toolbox

Plugins de FINAL FANTASY XIV para o [Dalamud](https://dalamud.dev).

## Plugins

| Plugin | O que faz |
| --- | --- |
| **MCDF Snapshot** (`/mcdfsnap`) | Salva um `.mcdf` do visual atual de um personagem próximo, do jeito que ele aparece na sua tela com mods. Requer Penumbra e Glamourer (Customize+ opcional). |

### MCDF Snapshot

1. Abra com `/mcdfsnap`, escolha a pasta de saída.
2. Clique em **Salvar** ao lado do jogador, ou mire nele e use `/mcdfsnap alvo`.
3. O arquivo fica em `Nome_Mundo_data.mcdf` e abre no Mare ou em clientes compatíveis.

O que entra: os arquivos que o Penumbra está usando naquele personagem agora, o estado do Glamourer,
o perfil do Customize+ e as manipulações. Animações e efeitos só entram se estiverem carregados no
momento (por exemplo, se a pessoa estiver usando a emote). Respeite quem fez os mods: peça
permissão antes de compartilhar o snapshot de outra pessoa.

## Desenvolvimento

Precisa do [.NET SDK 10](https://dotnet.microsoft.com/download) e de ter aberto o jogo pelo XIVLauncher com Dalamud pelo menos uma vez.

```powershell
powershell -ExecutionPolicy Bypass -File scripts/novo-plugin.ps1 -Nome MeuPlugin -Titulo "Meu Plugin"
dotnet build plugins/MeuPlugin
```

Para testar sem publicar: `/xlsettings` > **Experimental** > **Dev Plugin Locations**, adicione o caminho de
`plugins\MeuPlugin\bin\Debug\MeuPlugin.dll` e ative em `/xlplugins` > **Dev Tools**.

Para publicar: aumente `<Version>` no `.csproj`, faça commit e push para `main`. O GitHub Actions
compila tudo e atualiza o branch `dist`.

Se o nível de API do Dalamud mudar, atualize `Dalamud.NET.Sdk` em `global.json`, corrija o que
deixar de compilar, aumente as versões e publique de novo.
