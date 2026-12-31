using ChamberQ.Domain.Common;

namespace ChamberQ.Domain.Queue;

public static class QueueErrors
{
    public static readonly Error SessionNotFound = Error.NotFound("session.not_found", "The session does not exist.");
    public static readonly Error SerialNotFound = Error.NotFound("serial.not_found", "The serial does not exist in this session.");
    public static readonly Error InvalidTransition = Error.Conflict("session.invalid_transition", "That action is not possible in the session's current state.");
    public static readonly Error SessionNotInProgress = Error.Conflict("session.not_in_progress", "Start the session first.");
    public static readonly Error StaleView = Error.Conflict("queue.stale_view", "The queue has changed since your screen was updated. Refresh and try again.");
    public static readonly Error QueueEmpty = Error.Conflict("queue.empty", "No patients are waiting.");
    public static readonly Error NobodyArrived = Error.Conflict("queue.nobody_arrived", "Nobody waiting has arrived yet. Check patients in when they reach the chamber.");
    public static readonly Error ConsultationRunning = Error.Conflict("queue.consultation_running", "End the current consultation first.");
    public static readonly Error BookingClosed = Error.Conflict("serial.booking_closed", "This session is not taking serials.");
    public static readonly Error SessionFull = Error.Conflict("serial.session_full", "This session is full.");
    public static readonly Error TooManyCancellations = Error.Conflict("serial.too_many_cancellations",
        "You've cancelled this session's serial several times, so it can't be booked again in the app. Please ask the chamber assistant.");
    public static readonly Error AlreadyHasSerial = Error.Conflict("serial.duplicate", "This patient already has a serial in this session.");
    public static readonly Error InvalidSchedule = Error.Validation("session.invalid_schedule", "The end time must be after the start time and the capacity must be positive.");
}
