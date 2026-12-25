//
// Module seam: Flame's side. The loader fills the list of modules; Flame starts them and calls
// their callbacks at its hook markers.
//
// Every function here does nothing when no module is loaded.
//

#ifndef FLAME_PATCH_MODULES_H
#define FLAME_PATCH_MODULES_H

#include <flame_module.h>

namespace patch::modules {

    // Makes the options the loaded modules declare ordinary Flame options, [modules.<id>] in the
    // configuration file. Call it before the configuration is read.
    void registerOptions();

    // Calls init of every loaded module, in module order.
    void init();

    // Calls the callbacks registered for the event, in module order; SHUTDOWN in reverse.
    void fire(uint32_t event, void *data = nullptr);

    // True if a module listens to the event. A position that has to prepare data asks first, so that
    // without a listener the game does nothing it did not do before.
    bool listening(uint32_t event);

    // The data of the three loop events of the game loop that starts now.
    FlameLoopInfo beginLoop(uint32_t kind, uint32_t playMode, bool fromSave);

    void saveResult(const char *path, bool ok);
    void loadResult(const char *path, bool ok, bool inPlace, uint32_t tickBefore);

    // True: a module took this key transition, and the game must not see it.
    bool keyboard(uint32_t key, bool pressed, uint32_t timestamp);

    // Flame's front-end window tables are complete (dk2::WindowCfg**, ended by the id -1). Once.
    void frontendLayout(void **windows);

    // The pre-drawn labels of a front-end window (dk2::RenderButtonTextInfo*, ended by button id 0, or
    // null): returns the game's list, or Flame's copy of it with what the modules appended.
    void *frontendLabels(int32_t window, void *labels, uint32_t firstPicture);

    // What is behind the wrappers of modules in the render field of one button: the game's or Flame's
    // own function. Flame's code that knows a button by its render function asks here, so that a
    // wrapped button stays what it was. Returns fn itself when no module wrapped that button.
    void *frontendOriginal(int32_t window, uint32_t button, void *fn);

    // SHUTDOWN, if the modules were started. Once.
    void shutdown();

}

#endif  // FLAME_PATCH_MODULES_H
