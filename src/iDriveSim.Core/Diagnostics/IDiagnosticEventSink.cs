namespace iDriveSim.Core.Diagnostics;

public interface IDiagnosticEventSink
{
    void Publish(DiagnosticEvent diagnosticEvent);
}
