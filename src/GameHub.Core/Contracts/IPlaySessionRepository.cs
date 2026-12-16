using GameHub.Core.Domain;

namespace GameHub.Core.Contracts;

public interface IPlaySessionRepository
{
    Task AddAsync(PlaySession session, CancellationToken cancellationToken = default);
    Task UpdateAsync(PlaySession session, CancellationToken cancellationToken = default);
    Task CompleteWithGameAsync(PlaySession session, Game game, CancellationToken cancellationToken = default);
    Task AddManualWithGameAsync(PlaySession session, Game game, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PlaySession>> GetOpenSessionsAsync(CancellationToken cancellationToken = default);
}
