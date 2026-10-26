public interface IAppRuntimeStatusSink
{
    void OnNoSessions();

    void OnSessionObserved(SessionObservation session, SessionMatchDecision decision);

    void OnAcceptedSnapshot(NowPlayingSnapshot? snapshot);

    void OnExactStreamInfo(ExactStreamInfo? info, string? displayText);

    void OnStabilizerResult(StabilizerResult result);

    void OnArtworkLatency(string breakdown) { }
}
