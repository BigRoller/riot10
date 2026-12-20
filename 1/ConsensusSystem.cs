namespace TouristTrips.Server;

public enum NodeState
{
    Available,
    Failed
}

public enum NodeRole
{
    Follower,
    Leader
}

public sealed class ConsensusNode
{
    public ConsensusNode(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "ID узла должен быть положительным.");
        }

        Id = id;
    }

    public int Id { get; }
    public NodeState State { get; set; } = NodeState.Available;
    public NodeRole Role { get; set; } = NodeRole.Follower;
    public bool? Vote { get; set; }

    public override string ToString() => $"Node {Id}";
}

public sealed class ConsensusResult
{
    public string Value { get; init; } = "";
    public int YesVotes { get; init; }
    public int NoVotes { get; init; }
    public int Majority { get; init; }
    public bool Achieved { get; init; }
    public IReadOnlyDictionary<int, bool?> Votes { get; init; } =
        new Dictionary<int, bool?>();
}

public sealed class ConsensusSystem
{
    private readonly object _sync = new();
    private readonly Dictionary<int, ConsensusNode> _nodes;
    private readonly List<string> _journal = new();

    public ConsensusSystem(params int[] nodeIds)
    {
        int[] ids = nodeIds.Length == 0 ? [1, 2, 3, 4, 5] : nodeIds;
        if (ids.Distinct().Count() != ids.Length)
        {
            throw new ArgumentException("ID узлов должны быть уникальными.", nameof(nodeIds));
        }

        if (ids.Any(id => id <= 0))
        {
            throw new ArgumentException("Все ID узлов должны быть положительными.", nameof(nodeIds));
        }

        _nodes = ids.ToDictionary(id => id, id => new ConsensusNode(id));
        Log("Election started");
        ElectLeader();
    }

    public IReadOnlyList<ConsensusNode> Nodes
    {
        get
        {
            lock (_sync)
            {
                return _nodes.Values
                    .OrderBy(node => node.Id)
                    .Select(node => Clone(node))
                    .ToArray();
            }
        }
    }

    public IReadOnlyList<string> Journal
    {
        get
        {
            lock (_sync)
            {
                return _journal.ToArray();
            }
        }
    }

    public int TotalCount => _nodes.Count;

    public int Majority
    {
        get
        {
            lock (_sync)
            {
                return _nodes.Count / 2 + 1;
            }
        }
    }

    public ConsensusNode? Leader
    {
        get
        {
            lock (_sync)
            {
                return _nodes.Values
                    .Where(node => node.State == NodeState.Available &&
                                   node.Role == NodeRole.Leader)
                    .Select(node => Clone(node))
                    .SingleOrDefault();
            }
        }
    }

    public IReadOnlyList<ConsensusNode> AvailableNodes
    {
        get
        {
            lock (_sync)
            {
                return _nodes.Values
                    .Where(node => node.State == NodeState.Available)
                    .Select(node => Clone(node))
                    .ToArray();
            }
        }
    }

    public ConsensusNode ElectLeader()
    {
        lock (_sync)
        {
            Log("Election started");
            foreach (ConsensusNode node in _nodes.Values)
            {
                node.Role = NodeRole.Follower;
                Log($"Node {node.Id} {node.State.ToString().ToUpper()}");
            }

            ConsensusNode? candidate = _nodes.Values
                .Where(node => node.State == NodeState.Available)
                .OrderByDescending(node => node.Id)
                .FirstOrDefault();

            if (candidate is null)
            {
                Log("Election failed: no available node");
                throw new InvalidOperationException("Нет доступных узлов для выбора лидера.");
            }

            candidate.Role = NodeRole.Leader;
            Log($"Node {candidate.Id} elected as LEADER");
            return Clone(candidate);
        }
    }

    public bool MarkHeartbeatTimeout(int nodeId)
    {
        lock (_sync)
        {
            if (!_nodes.TryGetValue(nodeId, out ConsensusNode? node))
            {
                Log($"ERROR: Node {nodeId} unknown");
                throw new KeyNotFoundException($"Узел Node {nodeId} не найден.");
            }

            if (node.State == NodeState.Failed)
            {
                Log($"Node {nodeId} heartbeat timeout");
                return false;
            }

            Log($"Node {nodeId} heartbeat timeout");
            node.State = NodeState.Failed;
            node.Role = NodeRole.Follower;
            node.Vote = null;
            Log($"Node {nodeId} FAILED");

            if (node.Id == Leader?.Id)
            {
                TryElectAfterFailure();
            }
            else
            {
                TryElectAfterFailure();
            }

            return true;
        }
    }

    public void RestoreNode(int nodeId)
    {
        lock (_sync)
        {
            if (!_nodes.TryGetValue(nodeId, out ConsensusNode? node))
            {
                throw new KeyNotFoundException($"Узел Node {nodeId} не найден.");
            }

            node.State = NodeState.Available;
            node.Role = NodeRole.Follower;
            node.Vote = null;
            Log($"Node {nodeId} AVAILABLE");
            TryElectAfterFailure();
        }
    }

    public void SetVote(int nodeId, bool vote)
    {
        lock (_sync)
        {
            if (!_nodes.TryGetValue(nodeId, out ConsensusNode? node))
            {
                throw new KeyNotFoundException($"Узел Node {nodeId} не найден.");
            }

            if (node.State != NodeState.Available)
            {
                Log($"Node {nodeId} vote attempt FAILED: node unavailable");
                throw new InvalidOperationException($"Node {nodeId} недоступен и не может голосовать.");
            }

            node.Vote = vote;
            Log($"Node {nodeId} {(vote ? "YES" : "NO")}");
        }
    }

    public ConsensusResult Propose(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Предлагаемое значение не должно быть пустым.", nameof(value));
        }

        lock (_sync)
        {
            ConsensusNode? leader = _nodes.Values
                .FirstOrDefault(node =>
                    node.State == NodeState.Available &&
                    node.Role == NodeRole.Leader);

            if (leader is null)
            {
                TryElectAfterFailure();
                leader = _nodes.Values.FirstOrDefault(node =>
                    node.State == NodeState.Available &&
                    node.Role == NodeRole.Leader);
            }

            if (leader is null)
            {
                Log("Proposal rejected: no leader");
                return new ConsensusResult
                {
                    Value = value,
                    Majority = Majority,
                    Achieved = false
                };
            }

            Log($"Leader Node {leader.Id} PROPOSE BookingStatus={value}");

            Dictionary<int, bool?> votes = new();
            foreach (ConsensusNode node in _nodes.Values
                         .Where(candidate => candidate.State == NodeState.Available)
                         .OrderBy(candidate => candidate.Id))
            {
                bool yes = node.Vote ?? true;
                node.Vote = yes;
                votes[node.Id] = yes;
                Log($"Node {node.Id} {(yes ? "YES" : "NO")}");
            }

            int yesVotes = votes.Values.Count(vote => vote == true);
            int noVotes = votes.Values.Count(vote => vote == false);
            int majority = Majority;
            Log($"YES = {yesVotes}");
            Log($"NO = {noVotes}");
            Log($"Majority = {majority}");
            bool achieved = yesVotes >= majority;
            Log(achieved ? "CONSENSUS ACHIEVED" : "CONSENSUS NOT ACHIEVED");

            return new ConsensusResult
            {
                Value = value,
                YesVotes = yesVotes,
                NoVotes = noVotes,
                Majority = majority,
                Achieved = achieved,
                Votes = votes
            };
        }
    }

    private void TryElectAfterFailure()
    {
        foreach (ConsensusNode node in _nodes.Values)
        {
            node.Role = NodeRole.Follower;
        }

        ConsensusNode? candidate = _nodes.Values
            .Where(node => node.State == NodeState.Available)
            .OrderByDescending(node => node.Id)
            .FirstOrDefault();

        if (candidate is null)
        {
            Log("New election failed: no available node");
            return;
        }

        Log("New election started");
        candidate.Role = NodeRole.Leader;
        Log($"Node {candidate.Id} elected as LEADER");
    }

    private void Log(string message)
    {
        _journal.Add($"[{DateTime.Now:HH:mm:ss.fff}] {message}");
    }

    private static ConsensusNode Clone(ConsensusNode source)
    {
        return new ConsensusNode(source.Id)
        {
            State = source.State,
            Role = source.Role,
            Vote = source.Vote
        };
    }
}
