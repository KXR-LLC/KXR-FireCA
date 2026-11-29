// The Firebrand record and the probability of ignition (docs/07-suppression-spotting.md, "Firebrands").
// FirebrandModel in Firebrands.cs holds the same probability function for the CPU.
#ifndef FIRECA_FIREBRANDS_INCLUDED
#define FIRECA_FIREBRANDS_INCLUDED

// One slot of the Firebrand buffer. A slot with a life of 0 holds no Firebrand.
struct Firebrand
{
    float3 position;    // world position, m
    float age;          // s
    float3 velocity;    // m/s, for the display
    float life;         // the time for which the Firebrand burns, s. 0: the slot is free
    float2 launch;      // X and Z of the launch cell center, m
    uint id;            // the index of the random values of the Firebrand
    float pad;
};

// The fuel temperature of a cell, deg C. A sunlit cell has an insolation above 200 W/m2.
float FireCA_FuelTempC(float airTempC, float insolationWm2)
{
    return airTempC + (insolationWm2 > 200.0 ? 14.0 : 3.0);
}

// The probability that a Firebrand ignites the fuel where it lands. m is the 1-h fuel moisture as a fraction.
// The equations follow Schroeder (1969) in the form of the BEHAVE programs.
float FireCA_IgnitionProbability(float fuelTempC, float m)
{
    precise float q = 144.51 - 0.266 * fuelTempC - 0.00058 * fuelTempC * fuelTempC - fuelTempC * m
        + 18.54 * (1.0 - exp(-15.1 * m)) + 640.0 * m;
    if (q >= 400.0)
        return 0.0;
    return saturate(0.000048 * pow(0.1 * (400.0 - q), 4.3) / 50.0);
}

#endif
