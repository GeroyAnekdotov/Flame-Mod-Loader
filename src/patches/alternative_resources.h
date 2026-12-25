//
// Created by DiaLight on 11/27/2025.
//

#ifndef FLAME_ALTERNATIVE_RESOURCES_H
#define FLAME_ALTERNATIVE_RESOURCES_H

#include <string>
#include <vector>


namespace patch::alternative_resources {
    extern bool enabled;

    void init();

    const std::vector<std::string> &packs();     // the names of flame:alt-resources, in their order
    bool suggested(const std::string &name);     // part of the option's default value

    bool tryUse(char *outPath, int outSize, const char *fileName);

}


#endif // FLAME_ALTERNATIVE_RESOURCES_H
