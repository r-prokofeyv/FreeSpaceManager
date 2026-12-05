using FreeSpaceManager.Core.Model;

namespace FreeSpaceManager.Presentation.ViewModels;

/// <summary>Picks the node size by mode (FR-SCAN-08; in I2 — always "On disk").</summary>
internal delegate long SizeModeSelector(in NodeInfo info);
