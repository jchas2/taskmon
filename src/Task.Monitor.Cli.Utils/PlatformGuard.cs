// eng/Preprocessor.props defines one platform symbol for the build host. Without one, every
// platform block drops out and the build fails later with errors that don't point here. Every
// project references Cli.Utils, so this stops the build first.
#if !__WIN32__ && !__APPLE__ && !__LINUX__
#error No platform symbol is defined. eng/Preprocessor.props defines __WIN32__, __APPLE__ or __LINUX__ from the build host OS.
#endif

// __UNIX__ comes with __APPLE__ and __LINUX__ and never with __WIN32__. Without it, the code macOS
// and Linux share drops out; with __WIN32__, it lands on Windows. A script that overrides
// DefineConstants (eng/build.sh --check-platforms, build-linux.ps1) must pass both symbols.
#if (__APPLE__ || __LINUX__) && !__UNIX__
#error __APPLE__ and __LINUX__ need __UNIX__ as well. eng/Preprocessor.props defines both; a DefineConstants override must pass both.
#endif

#if __UNIX__ && (__WIN32__ || !(__APPLE__ || __LINUX__))
#error __UNIX__ is only for macOS and Linux builds. Define it with __APPLE__ or __LINUX__, never with __WIN32__.
#endif
