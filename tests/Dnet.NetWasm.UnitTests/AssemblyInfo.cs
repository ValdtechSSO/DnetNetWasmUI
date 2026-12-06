// NetWasm.UI has one renderer per process (TestRenderer serialises tests on it) and the overlay, toast,
// tooltip and spinner components run real timers. Test classes run one after another so that a timer of one
// test never lands while another test renders, and timing assertions are not starved by parallel classes.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
