namespace Centrum;

internal sealed partial class WindowEngine
{
    internal bool FindAvailableShortcut(int id)
    {
        // Préférer Ctrl+Maj, puis les autres combinaisons utiles, en explorant
        // toutes les touches supportées (F-keys, lettres, chiffres, navigation).
        int[] modifierCandidates =
        [
            2 | 4,       // Ctrl + Maj
            2 | 1,       // Ctrl + Alt
            4 | 1,       // Maj + Alt
            2 | 4 | 1,   // Ctrl + Maj + Alt
            2,           // Ctrl
            4,           // Maj
            1            // Alt
        ];

        // Ordre de préférence des touches : F1–F12 d'abord, puis lettres fréquentes.
        uint[] preferredKeys =
        [
            0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B, // F1–F12
            (uint)'C', (uint)'K', (uint)'M', (uint)'W', (uint)'Q', (uint)'E',
            (uint)'R', (uint)'T', (uint)'Y', (uint)'U', (uint)'I', (uint)'O',
            (uint)'P', (uint)'A', (uint)'S', (uint)'D', (uint)'F', (uint)'G',
            (uint)'H', (uint)'J', (uint)'L', (uint)'Z', (uint)'X', (uint)'V',
            (uint)'B', (uint)'N',
            (uint)'1', (uint)'2', (uint)'3', (uint)'4', (uint)'5',
            (uint)'6', (uint)'7', (uint)'8', (uint)'9', (uint)'0',
            0x20, 0x2D, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28
        ];

        var tried = new HashSet<(int, uint)>();
        foreach (int mods in modifierCandidates)
        {
            foreach (uint key in preferredKeys)
            {
                if (!IsValidShortcut(mods, key))
                    continue;
                if (!tried.Add((mods, key)))
                    continue;
                if (ChangeHotkey(id, mods, key))
                    return true;
            }
        }

        // Dernier recours : toutes les touches supportées restantes.
        foreach (int mods in modifierCandidates)
        {
            foreach (var option in SupportedShortcutKeys)
            {
                uint key = option.VirtualKey;
                if (!tried.Add((mods, key)))
                    continue;
                if (ChangeHotkey(id, mods, key))
                    return true;
            }
        }

        return false;
    }
}
