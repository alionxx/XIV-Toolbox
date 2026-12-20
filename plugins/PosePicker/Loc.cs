namespace PosePicker;

/// <summary>
/// Textos da interface e do chat. A chave é o texto em português; o inglês é o padrão.
/// "en" = inglês (padrão), "pt-BR" = português. Escolhido em Configurações.
/// Use Loc.T("texto") para texto fixo e Loc.F("texto com {0}", a) para texto com valores.
/// </summary>
public static class Loc
{
    public static string Lang { get; set; } = "en";

    public static bool PortugueseSelected => Lang == "pt-BR";

    public static string T(string pt) =>
        PortugueseSelected ? pt : (En.TryGetValue(pt, out var en) ? en : pt);

    public static string F(string pt, params object[] args) =>
        string.Format(T(pt), args);

    static readonly Dictionary<string, string> En = new()
    {
        // ---------- tipos de pose ----------
        ["Em pé"] = "Standing",
        ["Arma em punho"] = "Weapon drawn",
        ["Sentado na cadeira"] = "Sitting in a chair",
        ["Sentado no chão"] = "Sitting on the ground",
        ["Deitado"] = "Dozing",
        ["Guarda-chuva"] = "Parasol",
        ["Acessório"] = "Fashion accessory",
        ["Arma especial"] = "Special weapon",

        // ---------- janela pequena ----------
        ["Pose {0}"] = "Pose {0}",
        ["atual"] = "current",
        ["Usar esta pose"] = "Use this pose",
        ["Você já está nesta pose."] = "You are already in this pose.",
        ["Trocando... {0}/{1}"] = "Switching... {0}/{1}",
        ["Cancelar"] = "Cancel",
        ["Sem variantes aqui"] = "No variants here",
        ["Sente, deite ou fique em pé para ver as poses."] = "Sit, doze or stand to see the poses.",
        ["Fora do jogo"] = "Not in game",
        ["Entre com um personagem."] = "Log in with a character.",
        ["Configurações"] = "Settings",
        ["Fechar"] = "Close",
        ["Não deu para trocar a pose."] = "Could not change the pose.",

        // ---------- configurações ----------
        ["Tudo é salvo automaticamente."] = "Everything is saved automatically.",
        ["Janela"] = "Window",
        ["Como a janela pequena se comporta."] = "How the small window behaves.",
        ["Travar posição"] = "Lock position",
        ["Impede que a janela seja arrastada sem querer."] = "Keeps the window from being dragged by accident.",
        ["Mostrar poses em pé e com arma"] = "Show standing and weapon poses",
        ["Desligado: a lista só aparece sentado ou deitado."] = "Off: the list only appears while sitting or dozing.",
        ["Esconder quando não houver o que escolher"] = "Hide when there is nothing to pick",
        ["A janela some sozinha e volta quando houver variantes. Use /poses config para abrir estas configurações."] =
            "The window hides itself and comes back when there are variants. Use /poses config to open these settings.",
        ["Intervalo entre trocas (ms)"] = "Delay between changes (ms)",
        ["Para chegar numa pose o plugin usa /cpose quantas vezes for preciso. Aumente se alguma troca for ignorada."] =
            "To reach a pose the plugin uses /cpose as many times as needed. Raise it if a change gets skipped.",
        ["Nomes das poses"] = "Pose names",
        ["Dê um nome a cada variante (por exemplo, o mod que precisa dela)."] = "Name each variant (for example, the mod that needs it).",
        ["Tipo"] = "Type",
        ["Entre no jogo para ver quantas poses cada tipo tem."] = "Log in to see how many poses each type has.",
        ["Idioma"] = "Language",
        ["Comandos"] = "Commands",
        ["abre ou fecha a janela"] = "opens or closes the window",
        ["vai para a pose 2 do tipo atual"] = "goes to pose 2 of the current type",
        ["abre as configurações"] = "opens the settings",

        // ---------- aparência ----------
        ["Aparência"] = "Appearance",
        ["Muda na hora e fica salvo."] = "Changes instantly and is saved.",
        ["Cor de destaque"] = "Accent color",
        ["Fundo"] = "Background",
        ["Opacidade da janela (%)"] = "Window opacity (%)",
        ["Deixa o fundo da janela transparente para ver o jogo atrás."] = "Makes the window background see-through so you can see the game.",
        ["Tamanho do texto e da interface"] = "Text and interface size",
        ["Pequeno"] = "Small",
        ["Normal"] = "Normal",
        ["Grande"] = "Large",
        ["Enorme"] = "Huge",
        ["Ajuste fino (%)"] = "Fine tune (%)",
        ["Arraste e solte: o tamanho muda quando você solta."] = "Drag and release: the size changes when you let go.",
        ["Restaurar padrão"] = "Restore defaults",
        ["Escolher outra cor"] = "Pick another color",
        ["outra"] = "custom",
        ["Ouro"] = "Gold", ["Rosa"] = "Pink", ["Azul"] = "Blue", ["Verde"] = "Green",
        ["Roxo"] = "Purple", ["Ciano"] = "Cyan", ["Laranja"] = "Orange", ["Vermelho"] = "Red",
        ["Grafite"] = "Graphite", ["Carvão"] = "Charcoal", ["Vinho"] = "Wine",
        ["Floresta"] = "Forest", ["Meia-noite"] = "Midnight", ["Ardósia"] = "Slate",

        // ---------- comando ----------
        ["Abre a janela. \"/poses 2\" vai para a pose 2; \"/poses config\" abre as configurações."] =
            "Opens the window. \"/poses 2\" goes to pose 2; \"/poses config\" opens the settings.",
        ["[Pose Picker] Esta pose só tem {0} variante(s)."] = "[Pose Picker] This pose only has {0} variant(s).",
        ["[Pose Picker] Não há variantes para escolher agora."] = "[Pose Picker] There are no variants to pick right now.",
    };
}
