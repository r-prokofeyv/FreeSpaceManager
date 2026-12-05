namespace FreeSpaceManager.Presentation.Services;

/// <summary>Question dialog: the view model composes the texts, the adapter only shows it (<c>ContentDialog</c>).</summary>
public sealed record DialogRequest(string Title, string Content, string PrimaryText, string CloseText, DialogChoice DefaultChoice);
