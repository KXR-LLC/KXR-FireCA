// The seeded random function of the simulation (docs/06-instruction-tools.md, "Fixed schedule"). Every random value
// comes from a hash of the seed, the Tick number, an index of a cell or of a particle, and a stream number.
// LessonRandom in ActionLog.cs has the same function with the same results.
#ifndef FIRECA_RANDOM_INCLUDED
#define FIRECA_RANDOM_INCLUDED

// The 32-bit hash "lowbias32".
uint FireCA_HashU(uint x)
{
    x ^= x >> 16;
    x *= 0x7feb352du;
    x ^= x >> 15;
    x *= 0x846ca68bu;
    x ^= x >> 16;
    return x;
}

uint FireCA_HashOf(uint seed, uint tick, uint index, uint stream)
{
    uint h = FireCA_HashU(seed ^ 0x9e3779b9u);
    h = FireCA_HashU(h ^ tick);
    h = FireCA_HashU(h ^ index);
    return FireCA_HashU(h ^ (stream * 0x85ebca6bu + 1u));
}

// A value from 0 (included) to 1 (not included), with 24 bits.
float FireCA_Random(uint seed, uint tick, uint index, uint stream)
{
    return (float)(FireCA_HashOf(seed, tick, index, stream) >> 8) * (1.0 / 16777216.0);
}

#endif
