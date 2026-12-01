namespace Quill.Core.Models;

/// <summary>
/// One printing session = one animal. Never persisted; identity is the free-text Initials field.
/// </summary>
public sealed class SessionInfo
{
    public string Lab { get; set; } = "";
    public string Experiment { get; set; } = "";
    public string Initials { get; set; } = "";
    public string AnimalId { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;

    public string GetField(FieldRef field) => field switch
    {
        FieldRef.Lab => Lab,
        FieldRef.Experiment => Experiment,
        FieldRef.Initials => Initials,
        FieldRef.AnimalId => AnimalId,
        _ => "",
    };
}
