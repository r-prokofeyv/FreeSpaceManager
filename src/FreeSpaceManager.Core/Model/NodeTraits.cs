namespace FreeSpaceManager.Core.Model;

/// <summary>Флаги узла модели (03 §5.1, поле Flags).</summary>
[Flags]
public enum NodeTraits : ushort
{
    None = 0,

    /// <summary>Каталог.</summary>
    Directory = 1 << 0,

    /// <summary>Содержимое прочитано не полностью (ошибка доступа, отмена) — FR-SCAN-05.</summary>
    Incomplete = 1 << 1,

    /// <summary>Reparse-точка (любой тег).</summary>
    Reparse = 1 << 2,

    /// <summary>Облачный объект (облачный тег или атрибуты RECALL_*/OFFLINE) — FR-SCAN-07.</summary>
    Cloud = 1 << 3,

    /// <summary>Облачный каталог, который не раскрывался (содержимое не загружено, размер неизвестен).</summary>
    CloudNotLoaded = 1 << 4,

    /// <summary>Дополнительная жёсткая ссылка: размер учтён у «владельца» группы (FR-SCAN-09).</summary>
    HardLinkDup = 1 << 5,

    /// <summary>Виртуальный узел («Системное / неучтённое», FR-SCAN-10).</summary>
    Virtual = 1 << 6,

    /// <summary>Каталог-ссылка (суррогат имени), который не обходится (FR-SCAN-06).</summary>
    LinkNotFollowed = 1 << 7,

    /// <summary>Слот освобождён (узел удалён из модели).</summary>
    Removed = 1 << 15,
}
