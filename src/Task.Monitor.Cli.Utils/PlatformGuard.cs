// eng/Preprocessor.props defines one platform symbol for the build host. Without one, every
// platform block drops out and the build fails later with errors that don't point here. Every
// project references Cli.Utils, so this stops the build first.
#if !__WIN32__ && !__APPLE__ && !__LINUX__
#error No platform symbol is defined. eng/Preprocessor.props defines __WIN32__, __APPLE__ or __LINUX__ from the build host OS.
#endif
