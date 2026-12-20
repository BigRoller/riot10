using TouristTrips.Server;

namespace TouristTrips.Tests;

public class ConsensusTests
{
    [Fact]
    public void CreatesFiveUniqueNodes()
    {
        ConsensusSystem system = new();

        Assert.Equal(5, system.Nodes.Count);
        Assert.Equal(5, system.Nodes.Select(node => node.Id).Distinct().Count());
    }

    [Fact]
    public void RejectsDuplicateNodeIds()
    {
        Assert.Throws<ArgumentException>(() => new ConsensusSystem(1, 1, 2));
    }

    [Fact]
    public void ElectsAvailableNodeWithHighestId()
    {
        ConsensusSystem system = new();

        ConsensusNode leader = system.ElectLeader();

        Assert.Equal(5, leader.Id);
        Assert.Equal(NodeRole.Leader, leader.Role);
        Assert.Single(system.Nodes.Where(node => node.Role == NodeRole.Leader));
    }

    [Fact]
    public void CannotElectFailedNode()
    {
        ConsensusSystem system = new();
        system.MarkHeartbeatTimeout(5);

        ConsensusNode leader = system.ElectLeader();

        Assert.Equal(4, leader.Id);
        Assert.Equal(NodeState.Available, leader.State);
    }

    [Fact]
    public void LeaderFailureStartsNewElection()
    {
        ConsensusSystem system = new();
        system.MarkHeartbeatTimeout(5);

        ConsensusNode? leader = system.Leader;

        Assert.NotNull(leader);
        Assert.Equal(4, leader!.Id);
        Assert.Single(system.Nodes.Where(node => node.Role == NodeRole.Leader));
    }

    [Fact]
    public void MajorityForFiveNodesIsThree()
    {
        ConsensusSystem system = new();

        Assert.Equal(3, system.Majority);
    }

    [Fact]
    public void PositiveVotesReachConsensus()
    {
        ConsensusSystem system = new();

        ConsensusResult result = system.Propose("Confirmed");

        Assert.True(result.Achieved);
        Assert.Equal(5, result.YesVotes);
        Assert.Equal(3, result.Majority);
    }

    [Fact]
    public void NegativeVotesWithoutMajorityDoNotReachConsensus()
    {
        ConsensusSystem system = new();
        system.SetVote(1, false);
        system.SetVote(2, false);
        system.SetVote(3, false);

        ConsensusResult result = system.Propose("Rejected");

        Assert.False(result.Achieved);
        Assert.Equal(3, result.NoVotes);
    }

    [Fact]
    public void ThreeAvailableNodesCanReachConsensus()
    {
        ConsensusSystem system = new();
        system.MarkHeartbeatTimeout(4);
        system.MarkHeartbeatTimeout(5);

        ConsensusResult result = system.Propose("Confirmed");

        Assert.True(result.Achieved);
        Assert.Equal(3, result.YesVotes);
    }

    [Fact]
    public void TwoAvailableNodesCannotReachConsensus()
    {
        ConsensusSystem system = new();
        system.MarkHeartbeatTimeout(3);
        system.MarkHeartbeatTimeout(4);
        system.MarkHeartbeatTimeout(5);

        ConsensusResult result = system.Propose("Blocked");

        Assert.False(result.Achieved);
        Assert.Equal(2, result.YesVotes);
        Assert.Equal(3, result.Majority);
    }

    [Fact]
    public void FailedNodeCannotVote()
    {
        ConsensusSystem system = new();
        system.MarkHeartbeatTimeout(5);

        Assert.Throws<InvalidOperationException>(() => system.SetVote(5, true));
    }

    [Fact]
    public void RestoringNodeAddsItBackAsAvailableFollower()
    {
        ConsensusSystem system = new();
        system.MarkHeartbeatTimeout(5);
        system.RestoreNode(5);

        ConsensusNode node = system.Nodes.Single(candidate => candidate.Id == 5);

        Assert.Equal(NodeState.Available, node.State);
        Assert.Equal(NodeRole.Leader, node.Role);
        Assert.Equal(5, system.Leader!.Id);
    }
}
