using Floodlight.Core.Models;
using System.Threading.Tasks;

namespace Floodlight.Core.Interfaces;

public interface IDataProvider
{
    Task<GameWorld> LoadGameWorldAsync();
}
