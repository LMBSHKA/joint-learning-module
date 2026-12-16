namespace Models.Interfaces;

public interface IVersioned : IEntity
{
    int Version { get; set; }
}
