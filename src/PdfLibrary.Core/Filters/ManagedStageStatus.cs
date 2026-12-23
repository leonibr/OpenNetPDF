namespace PdfLibrary;

// Complete means EOD and the entire upstream extent were validated. NeedInput
// after EOD deliberately asks the scheduler to finish the upstream stage.
internal enum ManagedStageStatus { NeedInput, NeedOutput, Complete }
