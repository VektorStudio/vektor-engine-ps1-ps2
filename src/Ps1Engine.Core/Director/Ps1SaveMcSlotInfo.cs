namespace Ps1Engine.Core.Director;

/// <summary>
/// Informações de um dos 15 slots de 8 KB do memory card, usadas pela tela de save do Studio.
/// (O restante do antigo Ps1SaveMcDirector não tinha uso e foi arquivado no DT-18; o formato real do
/// cartão está em <see cref="Ps1Engine.Core.Assets.Save.MemoryCardFormat"/>.)
/// </summary>
public sealed class Ps1SaveMcSlotInfo
{
    public int SlotIndex { get; set; }
    public bool IsOccupied { get; set; }
    public int BlockCount { get; set; } = 1;
    public string Title { get; set; } = string.Empty;
    public string ProductCode { get; set; } = string.Empty;
}
