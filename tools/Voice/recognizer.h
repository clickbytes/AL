#pragma once
#include "recording.h"
#include <c-api.h>
#include <memory>
#include <stdexcept>
#include <string>

class Recognizer {
    using Handle = std::unique_ptr<const SherpaOnnxOfflineRecognizer, decltype(&SherpaOnnxDestroyOfflineRecognizer)>;
    Handle model{nullptr, SherpaOnnxDestroyOfflineRecognizer};

public:
    Recognizer(const std::string & dir, int threads, bool cuda) {
        auto encoder = dir + (cuda ? "/encoder.fp16.onnx" : "/encoder.int8.onnx");
        auto decoder = dir + (cuda ? "/decoder.onnx" : "/decoder.int8.onnx");
        auto joiner = dir + (cuda ? "/joiner.onnx" : "/joiner.int8.onnx");
        auto tokens = dir + "/tokens.txt";
        SherpaOnnxOfflineRecognizerConfig config{};
        config.feat_config.sample_rate = rate;
        config.feat_config.feature_dim = 128;
        config.model_config.transducer.encoder = encoder.c_str();
        config.model_config.transducer.decoder = decoder.c_str();
        config.model_config.transducer.joiner = joiner.c_str();
        config.model_config.tokens = tokens.c_str();
        config.model_config.provider = cuda ? "cuda" : "cpu";
        config.model_config.model_type = "nemo_transducer";
        config.model_config.num_threads = threads;
        config.decoding_method = "greedy_search";
        model.reset(SherpaOnnxCreateOfflineRecognizer(&config));
        if (!model) throw std::runtime_error("Cannot initialize the speech model.");
    }

    std::string decode(const Samples & pcm) const {
        if (pcm.size() < rate / 5 ||
            std::none_of(pcm.begin(), pcm.end(), [](int s) { return s > 64 || s < -64; })) return {};
        std::vector<float> audio(pcm.size());
        std::transform(pcm.begin(), pcm.end(), audio.begin(), [](int16_t s) { return s / 32768.0f; });
        std::unique_ptr<const SherpaOnnxOfflineStream, decltype(&SherpaOnnxDestroyOfflineStream)> stream(
            SherpaOnnxCreateOfflineStream(model.get()), SherpaOnnxDestroyOfflineStream);
        if (!stream) throw std::runtime_error("Cannot start recognition.");
        SherpaOnnxAcceptWaveformOffline(stream.get(), rate, audio.data(), static_cast<int>(audio.size()));
        SherpaOnnxDecodeOfflineStream(model.get(), stream.get());
        std::unique_ptr<const SherpaOnnxOfflineRecognizerResult, decltype(&SherpaOnnxDestroyOfflineRecognizerResult)> result(
            SherpaOnnxGetOfflineStreamResult(stream.get()), SherpaOnnxDestroyOfflineRecognizerResult);
        if (!result) throw std::runtime_error("No recognition result.");
        std::string text = result->text ? result->text : "";
        for (char & ch : text) if (static_cast<unsigned char>(ch) < 32 || ch == 127) ch = ' ';
        return text;
    }
};
