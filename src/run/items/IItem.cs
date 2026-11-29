namespace GrimSpace.Run.Items;

public interface IItem
{
	string Id { get; }
	IItem Clone();
}
