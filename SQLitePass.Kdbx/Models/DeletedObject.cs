using System;

namespace DgNet.Keepass;

public class DeletedObject
{
    public Guid Uuid { get; set; }
    public DateTime DeletionTime { get; set; }
}
