#pragma once

#include "ro_city/city.hpp"

namespace ro_city {

// Fills City::lamps and City::shore from the objects, when a city is read.
void survey(City& city);

} // namespace ro_city
