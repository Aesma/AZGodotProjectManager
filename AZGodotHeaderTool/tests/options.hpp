#pragma once
#include <string_view>

inline std::string_view trim(std::string_view s) {
    const auto begin = s.find_first_not_of(" \t\r\n");
    return begin == s.npos ? std::string_view{} : s.substr(begin, s.find_last_not_of(" \t\r\n") - begin + 1);
}

// The sample processors accept comma-separated flags and key=value arguments.
template<class Callback> void each_option(std::string_view text, Callback option) {
    size_t start = 0;
    int depth = 0;
    char quote = 0;
    for (size_t i = 0; i <= text.size(); ++i) {
        const char c = i < text.size() ? text[i] : ',';
        if (quote) {
            if (c == '\\' && i + 1 < text.size()) {
                ++i;
            } else if (c == quote) {
                quote = 0;
            }
        } else if (c == '"' || c == '\'') {
            quote = c;
        } else if (c == '(' || c == '[' || c == '{') {
            ++depth;
        } else if (c == ')' || c == ']' || c == '}') {
            --depth;
        } else if (c == ',' && depth == 0) {
            auto part = text.substr(start, i - start);
            auto equals = part.find('=');
            option(
                trim(part.substr(0, equals)),
                equals == part.npos ? std::string_view{} : trim(part.substr(equals + 1))
            );
            start = i + 1;
        }
    }
}
